export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export interface ExceptionSummary {
  exceptionId: string;
  paymentId: string;
  ruleCode: string;
  severity: 'High' | 'Medium';
  status: string;
  endToEndId: string;
  creditorIbanMasked: string;
  raisedAt: string;
}

export interface PaymentDetail {
  endToEndId: string;
  debtorIban: string;
  creditorIban: string;
  amount: number;
  currency: string;
  valueDate: string;
  status: string;
}

export interface LedgerEntryDetail {
  entryId: string;
  type: string;
  amount: number;
  currency: string;
  createdAt: string;
}

export interface ExceptionDetail {
  exceptionId: string;
  paymentId: string;
  ruleCode: string;
  severity: 'High' | 'Medium';
  status: string;
  message: string;
  raisedAt: string;
  payment: PaymentDetail;
  ledger: LedgerEntryDetail[];
  rowVersion: string;
}

export interface TimelineEvent {
  id: string;
  eventType: string;
  occurredAt: string;
  data: unknown;
}

export interface FileStatus {
  fileId: string;
  externalFileId: string;
  clientId: string;
  receivedAt: string;
  paymentCount: number;
  clearedCount: number;
  exceptionCount: number;
  pendingCount: number;
  status: 'Received' | 'Processing' | 'Complete';
  originalFileArchived: boolean;
}

export interface ApprovalRequest {
  approvalRequestId: string;
  exceptionId: string;
  paymentId: string;
  status: 'Pending' | 'Approved' | 'Rejected';
  requestedBy: string;
  requestedAt: string;
  decidedBy: string | null;
  decidedAt: string | null;
  reason: string | null;
}

// The triage agent (agents/petra_assistant, FastAPI) serializes its
// responses with Pydantic's default snake_case field names, unlike the
// .NET API above - these interfaces match that wire shape as-is rather
// than normalizing it to camelCase, so they stay honest about which
// service actually sent them.

export type Action = 'release' | 'reject' | 'escalate';

export interface Citation {
  doc_id: string;
  chunk_id: string;
  quote: string;
}

export interface Recommendation {
  action: Action;
  citations: Citation[];
  rationale: string;
  confidence: number;
}

export interface Critique {
  confidence: number;
  contradicts_policy: boolean;
  notes: string;
}

// The reconciliation and compliance-review specialists (add-supervisor-specialist-agents)
// mirror agents/petra_assistant/reconciliation/schemas.py's ReconciliationFinding and
// agents/compliance_reviewer/compliance_reviewer/schemas.py's Verdict/Flag field-for-field.

export type MatchStatus = 'exact_match' | 'exact_match_mismatch' | 'near_match' | 'no_match';

export type PostingStatus = 'not_posted' | 'posted' | 'posted_twice';

export interface ExpectedPaymentCandidate {
  expected_payment_id: string;
  end_to_end_id: string;
  client_id: string;
  amount: number;
  currency: string;
  reason: string;
}

export interface ReconciliationFinding {
  match_status: MatchStatus;
  mismatches: string[];
  candidates: ExpectedPaymentCandidate[];
  posting_status: PostingStatus;
  proposed_correction: string | null;
  evidence_ids: string[];
}

export type ComplianceVerdict = 'pass' | 'flags' | 'block';

export interface ComplianceFlag {
  code: string;
  detail: string;
}

export interface PendingApproval {
  exception_id: string;
  severity: string;
  data_sensitive: boolean;
  recommendation: Recommendation;
  citations_verified: Citation[];
  citations_flagged: Citation[];
  critique: Critique | null;
  escalated: boolean;
  reconciliation_finding: ReconciliationFinding | null;
  compliance_verdict: ComplianceVerdict | null;
  compliance_flags: ComplianceFlag[];
}

export type TriageStatus =
  | { status: 'in_progress' }
  | { status: 'paused'; pending_approval: PendingApproval }
  | {
      status: 'finalized';
      final_status: string;
      recommendation: Recommendation | null;
      reconciliation_finding: ReconciliationFinding | null;
      compliance_verdict: ComplianceVerdict | null;
      compliance_flags: ComplianceFlag[];
    };
