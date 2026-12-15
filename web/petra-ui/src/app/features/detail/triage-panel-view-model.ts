import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { OperationsApiService } from '../../core/api/operations-api.service';
import { TriageApiService } from '../../core/api/triage-api.service';
import { ApprovalRequest, TriageStatus } from '../../core/api/models';

function delay(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

@Injectable()
export class TriagePanelViewModel {
  private readonly triageApi = inject(TriageApiService);
  private readonly operationsApi = inject(OperationsApiService);

  private exceptionId = '';

  readonly triageStatus = signal<TriageStatus | null>(null);
  readonly approvalRequest = signal<ApprovalRequest | null>(null);

  readonly loadingStatus = signal(false);
  readonly runningTriage = signal(false);
  readonly requestingApproval = signal(false);
  readonly decidingApproval = signal(false);

  readonly error = signal<string | null>(null);

  async load(exceptionId: string): Promise<void> {
    this.exceptionId = exceptionId;
    this.loadingStatus.set(true);
    this.error.set(null);
    try {
      const [status, approval] = await Promise.all([
        this.fetchTriageStatus(),
        firstValueFrom(this.operationsApi.getApprovalRequest(exceptionId)),
      ]);
      this.triageStatus.set(status);
      this.approvalRequest.set(approval);
    } finally {
      this.loadingStatus.set(false);
    }
  }

  async runTriage(): Promise<void> {
    this.runningTriage.set(true);
    this.error.set(null);
    try {
      const status = await firstValueFrom(this.triageApi.startTriage(this.exceptionId));
      this.triageStatus.set(status);
    } catch (err: unknown) {
      this.error.set(this.describeError(err, 'Triage run failed.'));
    } finally {
      this.runningTriage.set(false);
    }
  }

  async requestApproval(): Promise<void> {
    this.requestingApproval.set(true);
    this.error.set(null);
    try {
      const request = await firstValueFrom(this.operationsApi.requestApproval(this.exceptionId));
      this.approvalRequest.set(request);
    } catch (err: unknown) {
      this.error.set(this.describeError(err, 'Could not request approval.'));
    } finally {
      this.requestingApproval.set(false);
    }
  }

  async decide(decision: 'Approve' | 'Reject', reason: string): Promise<void> {
    const approvalRequestId = this.approvalRequest()?.approvalRequestId;
    if (!approvalRequestId) return;

    this.decidingApproval.set(true);
    this.error.set(null);
    try {
      const decided = await firstValueFrom(
        this.operationsApi.decideApproval(approvalRequestId, decision, reason || null),
      );
      this.approvalRequest.set(decided);
      await this.pollForResumption();
    } catch (err: unknown) {
      this.error.set(this.describeError(err, 'Could not record the decision.'));
    } finally {
      this.decidingApproval.set(false);
    }
  }

  async refreshStatus(): Promise<void> {
    this.triageStatus.set(await this.fetchTriageStatus());
  }

  // The decision above only writes SQL + the outbox; the agent resumes
  // asynchronously once its Kafka consumer picks up the resulting
  // exception.resolved event, so "finalized" doesn't necessarily show up
  // the instant the decision call returns. A few short-interval checks
  // cover the normal case without the panel needing real push updates.
  private async pollForResumption(): Promise<void> {
    for (let attempt = 0; attempt < 5; attempt++) {
      await delay(1000);
      const status = await this.fetchTriageStatus();
      this.triageStatus.set(status);
      if (status?.status === 'finalized') return;
    }
  }

  private async fetchTriageStatus(): Promise<TriageStatus | null> {
    try {
      return await firstValueFrom(this.triageApi.getTriageStatus(this.exceptionId));
    } catch {
      return null;
    }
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
