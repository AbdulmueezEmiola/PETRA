import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { TriagePanelComponent } from './triage-panel.component';
import { OperationsApiService } from '../../core/api/operations-api.service';
import { TriageApiService } from '../../core/api/triage-api.service';
import { DevIdentityService } from '../../core/dev-identity.service';
import { ApprovalRequest, PendingApproval, TriageStatus } from '../../core/api/models';

describe('TriagePanelComponent - specialist findings (informational only)', () => {
  const basePending: PendingApproval = {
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
  };

  function setup(status: TriageStatus, approval: ApprovalRequest | null = null) {
    const triageStub = { getTriageStatus: vi.fn(() => of(status)), startTriage: vi.fn() };
    const operationsStub = {
      getApprovalRequest: vi.fn(() => of(approval)),
      requestApproval: vi.fn(),
      decideApproval: vi.fn(),
    };
    TestBed.configureTestingModule({
      imports: [TriagePanelComponent],
      providers: [
        { provide: TriageApiService, useValue: triageStub },
        { provide: OperationsApiService, useValue: operationsStub },
      ],
    });
    const fixture = TestBed.createComponent(TriagePanelComponent);
    fixture.componentRef.setInput('exceptionId', 'e1');
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    localStorage.clear();
  });

  it('renders both the reconciliation finding and the compliance verdict when present', async () => {
    const status: TriageStatus = {
      status: 'paused',
      pending_approval: {
        ...basePending,
        reconciliation_finding: {
          match_status: 'exact_match_mismatch',
          mismatches: ['amount'],
          candidates: [],
          posting_status: 'not_posted',
          proposed_correction: 'Repost at the corrected amount.',
          evidence_ids: [],
        },
        compliance_verdict: 'flags',
        compliance_flags: [{ code: 'LARGE_AMOUNT', detail: 'exceeds threshold' }],
      },
    };
    const fixture = setup(status);
    await fixture.componentInstance.vm.load('e1');
    fixture.detectChanges();

    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('exact_match_mismatch');
    expect(text).toContain('amount');
    expect(text).toContain('Repost at the corrected amount.');
    expect(text).toContain('LARGE_AMOUNT');
    expect(text).toContain('exceeds threshold');
  });

  it('renders neither section when both findings are absent, without error', async () => {
    const status: TriageStatus = { status: 'paused', pending_approval: { ...basePending } };
    const fixture = setup(status);
    await fixture.componentInstance.vm.load('e1');
    fixture.detectChanges();

    const text = fixture.nativeElement.textContent as string;
    expect(text).not.toContain('Reconciliation');
    expect(text).not.toContain('Compliance review');
  });

  it('keeps Approve/Reject enabled for an Approver even with a "block" compliance verdict', async () => {
    const status: TriageStatus = {
      status: 'paused',
      pending_approval: {
        ...basePending,
        compliance_verdict: 'block',
        compliance_flags: [{ code: 'JURISDICTION_NOT_ESCALATED', detail: 'needs escalation' }],
      },
    };
    const approval: ApprovalRequest = {
      approvalRequestId: 'a1',
      exceptionId: 'e1',
      paymentId: 'p1',
      status: 'Pending',
      requestedBy: 'Aisha',
      requestedAt: new Date().toISOString(),
      decidedBy: null,
      decidedAt: null,
      reason: null,
    };
    const fixture = setup(status, approval);
    TestBed.inject(DevIdentityService).switchTo('Abdul');
    await fixture.componentInstance.vm.load('e1');
    fixture.detectChanges();

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    const approve = buttons.find((b) => b.textContent?.trim() === 'Approve');
    const reject = buttons.find((b) => b.textContent?.trim() === 'Reject');

    expect(approve).toBeDefined();
    expect(reject).toBeDefined();
    expect(approve!.disabled).toBe(false);
    expect(reject!.disabled).toBe(false);
    expect(fixture.nativeElement.textContent).toContain('block');
  });
});
