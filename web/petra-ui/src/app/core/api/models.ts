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
