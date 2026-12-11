import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ExceptionDetail, TimelineEvent } from '../../core/api/models';
import { OperationsApiService } from '../../core/api/operations-api.service';

@Injectable()
export class DetailViewModel {
  private readonly api = inject(OperationsApiService);

  private readonly currentId = signal<string | null>(null);

  readonly detail = signal<ExceptionDetail | null>(null);
  readonly timeline = signal<TimelineEvent[]>([]);

  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  async load(exceptionId: string): Promise<void> {
    this.currentId.set(exceptionId);
    this.loading.set(true);
    this.error.set(null);
    try {
      const [detail, timeline] = await Promise.all([
        firstValueFrom(this.api.getException(exceptionId)),
        firstValueFrom(this.api.getTimeline(exceptionId)),
      ]);
      this.detail.set(detail);
      this.timeline.set(timeline);
    } catch (err: unknown) {
      this.detail.set(null);
      this.timeline.set([]);
      this.error.set(err instanceof Error ? err.message : 'Failed to load exception detail.');
    } finally {
      this.loading.set(false);
    }
  }

  reload(): void {
    const id = this.currentId();
    if (id) void this.load(id);
  }
}
