import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { IngestionApiService } from '../../core/api/ingestion-api.service';
import { OperationsApiService } from '../../core/api/operations-api.service';
import { ExceptionSummary, FileStatus } from '../../core/api/models';
import { DEMO_SCENARIOS, DemoScenario, buildPaymentFileXml } from './demo-scenarios';

function delay(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

const MAX_POLL_ATTEMPTS = 15;

@Injectable()
export class DemoViewModel {
  private readonly ingestionApi = inject(IngestionApiService);
  private readonly operationsApi = inject(OperationsApiService);

  readonly scenarios: readonly DemoScenario[] = DEMO_SCENARIOS;
  readonly selectedScenarioId = signal(DEMO_SCENARIOS[0].id);
  readonly selectedScenario = computed(
    () => this.scenarios.find((s) => s.id === this.selectedScenarioId())!,
  );

  readonly generatedFileId = signal<string | null>(null);
  readonly generatedXml = signal<string | null>(null);

  readonly uploading = signal(false);
  readonly polling = signal(false);
  readonly fileStatus = signal<FileStatus | null>(null);
  readonly resultingExceptions = signal<ExceptionSummary[]>([]);

  readonly error = signal<string | null>(null);

  readonly busy = computed(() => this.uploading() || this.polling());

  selectScenario(id: string): void {
    this.selectedScenarioId.set(id);
    this.reset();
  }

  generate(): void {
    const runSeed = Date.now();
    const fileId = `F-DEMO-${runSeed}`;
    const xml = buildPaymentFileXml(fileId, 'ACME', this.selectedScenario().buildPayments(runSeed));
    this.generatedFileId.set(fileId);
    this.generatedXml.set(xml);
    this.fileStatus.set(null);
    this.resultingExceptions.set([]);
    this.error.set(null);
  }

  async upload(): Promise<void> {
    const xml = this.generatedXml();
    if (!xml) return;

    this.uploading.set(true);
    this.error.set(null);
    try {
      const uploaded = await firstValueFrom(this.ingestionApi.uploadFile(xml));
      await this.pollUntilComplete(uploaded.fileId);
    } catch (err: unknown) {
      this.error.set(this.describeError(err, 'Upload failed.'));
    } finally {
      this.uploading.set(false);
    }
  }

  private async pollUntilComplete(fileId: string): Promise<void> {
    this.polling.set(true);
    try {
      for (let attempt = 0; attempt < MAX_POLL_ATTEMPTS; attempt++) {
        const status = await firstValueFrom(this.ingestionApi.getFileStatus(fileId));
        this.fileStatus.set(status);
        if (status.status === 'Complete') {
          await this.loadResultingExceptions(status.fileId, status.exceptionCount);
          return;
        }
        await delay(1000);
      }
      this.error.set(
        'Processing is taking longer than expected - check the queue page directly.',
      );
    } finally {
      this.polling.set(false);
    }
  }

  private async loadResultingExceptions(fileId: string, expectedCount: number): Promise<void> {
    if (expectedCount === 0) {
      this.resultingExceptions.set([]);
      return;
    }
    try {
      const page = await firstValueFrom(
        this.operationsApi.listExceptions({ fileId, page: 0, pageSize: Math.max(expectedCount, 20) }),
      );
      this.resultingExceptions.set(page.items);
    } catch {
      this.resultingExceptions.set([]);
    }
  }

  private reset(): void {
    this.generatedFileId.set(null);
    this.generatedXml.set(null);
    this.fileStatus.set(null);
    this.resultingExceptions.set([]);
    this.error.set(null);
  }

  private describeError(err: unknown, fallback: string): string {
    if (err && typeof err === 'object' && 'error' in err) {
      const body = (err as { error?: { detail?: string; title?: string } }).error;
      if (body?.detail) return body.detail;
      if (body?.title) return body.title;
    }
    return fallback;
  }
}
