import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi, type Mocked } from 'vitest';
import { TriagePanelViewModel } from './triage-panel-view-model';
import { OperationsApiService } from '../../core/api/operations-api.service';
import { TriageApiService } from '../../core/api/triage-api.service';
import { ApprovalRequest, TriageStatus } from '../../core/api/models';

describe('TriagePanelViewModel', () => {
  let operationsApi: Mocked<OperationsApiService>;
  let triageApi: Mocked<TriageApiService>;
  let vm: TriagePanelViewModel;

  const approval: ApprovalRequest = {
    approvalRequestId: 'a1',
    exceptionId: 'e1',
    paymentId: 'p1',
    status: 'Pending',
    requestedBy: 'aisha',
    requestedAt: new Date().toISOString(),
    decidedBy: null,
    decidedAt: null,
    reason: null,
  };

  const paused: TriageStatus = {
    status: 'paused',
    pending_approval: {
      exception_id: 'e1',
      severity: 'High',
      data_sensitive: false,
      recommendation: { action: 'escalate', citations: [], rationale: 'r', confidence: 0.9 },
      citations_verified: [],
      citations_flagged: [],
      critique: null,
      escalated: false,
      reconciliation_finding: null,
      compliance_verdict: null,
      compliance_flags: [],
    },
  };

  const finalized: TriageStatus = {
    status: 'finalized',
    final_status: 'Approved',
    recommendation: null,
    reconciliation_finding: null,
    compliance_verdict: null,
    compliance_flags: [],
  };

  beforeEach(() => {
    const operationsStub = {
      getApprovalRequest: vi.fn(),
      requestApproval: vi.fn(),
      decideApproval: vi.fn(),
    };
    const triageStub = { startTriage: vi.fn(), getTriageStatus: vi.fn() };
    TestBed.configureTestingModule({
      providers: [
        TriagePanelViewModel,
        { provide: OperationsApiService, useValue: operationsStub },
        { provide: TriageApiService, useValue: triageStub },
      ],
    });
    operationsApi = TestBed.inject(OperationsApiService) as Mocked<OperationsApiService>;
    triageApi = TestBed.inject(TriageApiService) as Mocked<TriageApiService>;
    vm = TestBed.inject(TriagePanelViewModel);
  });

  it('load combines triage status and approval request', async () => {
    triageApi.getTriageStatus.mockReturnValue(of(paused));
    operationsApi.getApprovalRequest.mockReturnValue(of(approval));

    await vm.load('e1');

    expect(vm.triageStatus()).toEqual(paused);
    expect(vm.approvalRequest()).toEqual(approval);
    expect(vm.loadingStatus()).toBe(false);
  });

  it('load treats a 404 (no triage run yet) as null, not an error', async () => {
    triageApi.getTriageStatus.mockReturnValue(throwError(() => new Error('404')));
    operationsApi.getApprovalRequest.mockReturnValue(of(null));

    await vm.load('e1');

    expect(vm.triageStatus()).toBeNull();
    expect(vm.error()).toBeNull();
  });

  it('runTriage sets the resulting status', async () => {
    triageApi.getTriageStatus.mockReturnValue(throwError(() => new Error('none')));
    operationsApi.getApprovalRequest.mockReturnValue(of(null));
    triageApi.startTriage.mockReturnValue(of(paused));

    await vm.load('e1');
    await vm.runTriage();

    expect(vm.triageStatus()).toEqual(paused);
    expect(vm.runningTriage()).toBe(false);
  });

  it('runTriage surfaces a server-provided error detail', async () => {
    triageApi.getTriageStatus.mockReturnValue(throwError(() => new Error('none')));
    operationsApi.getApprovalRequest.mockReturnValue(of(null));
    triageApi.startTriage.mockReturnValue(
      throwError(() => ({ error: { detail: 'model provider unavailable' } })),
    );
    await vm.load('e1');

    await vm.runTriage();

    expect(vm.error()).toBe('model provider unavailable');
  });

  it('requestApproval stores the created approval request', async () => {
    triageApi.getTriageStatus.mockReturnValue(of(paused));
    operationsApi.getApprovalRequest.mockReturnValue(of(null));
    operationsApi.requestApproval.mockReturnValue(of(approval));
    await vm.load('e1');

    await vm.requestApproval();

    expect(vm.approvalRequest()).toEqual(approval);
  });

  describe('decide', () => {
    beforeEach(async () => {
      triageApi.getTriageStatus.mockReturnValue(of(paused));
      operationsApi.getApprovalRequest.mockReturnValue(of(approval));
      await vm.load('e1');
    });

    it('does nothing when there is no approval request to decide on', async () => {
      operationsApi.getApprovalRequest.mockReturnValue(of(null));
      await vm.load('e1');

      await vm.decide('Approve', '');

      expect(operationsApi.decideApproval).not.toHaveBeenCalled();
    });

    it('polls until the agent reports finalized', async () => {
      vi.useFakeTimers();
      try {
        const decided = { ...approval, status: 'Approved' as const, decidedBy: 'priya' };
        operationsApi.decideApproval.mockReturnValue(of(decided));
        triageApi.getTriageStatus
          .mockReturnValueOnce(of(paused))
          .mockReturnValueOnce(of(finalized));

        const decision = vm.decide('Approve', 'looks fine');
        // Two poll attempts needed: the first getTriageStatus() still
        // reports paused, the second reports finalized - one delay(1000)
        // precedes each.
        await vi.advanceTimersByTimeAsync(2000);
        await decision;

        expect(vm.approvalRequest()).toEqual(decided);
        expect(vm.triageStatus()).toEqual(finalized);
      } finally {
        vi.useRealTimers();
      }
    });

    it('stops polling after five attempts even if never finalized', async () => {
      vi.useFakeTimers();
      try {
        operationsApi.decideApproval.mockReturnValue(of({ ...approval, status: 'Approved' as const }));
        triageApi.getTriageStatus.mockReturnValue(of(paused));

        const decision = vm.decide('Approve', '');
        await vi.advanceTimersByTimeAsync(5000);
        await decision;

        expect(triageApi.getTriageStatus).toHaveBeenCalledTimes(1 + 5); // initial load + 5 polls
        expect(vm.triageStatus()).toEqual(paused);
      } finally {
        vi.useRealTimers();
      }
    });
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });
});
