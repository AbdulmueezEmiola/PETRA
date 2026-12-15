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

export interface PendingApproval {
  exception_id: string;
  severity: string;
  data_sensitive: boolean;
  recommendation: Recommendation;
  citations_verified: Citation[];
  citations_flagged: Citation[];
  critique: Critique | null;
  escalated: boolean;
}

export type TriageStatus =
  | { status: 'in_progress' }
  | { status: 'paused'; pending_approval: PendingApproval }
  | { status: 'finalized'; final_status: string; recommendation: Recommendation | null };
