import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Observable, catchError, of, throwError } from 'rxjs';
import {
  ApprovalRequest,
  ExceptionDetail,
  ExceptionSummary,
  PagedResult,
  TimelineEvent,
} from './models';

@Injectable({ providedIn: 'root' })
export class OperationsApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api';

  listExceptions(filter: {
    status?: string;
    severity?: string;
    fileId?: string;
    page?: number;
    pageSize?: number;
  }): Observable<PagedResult<ExceptionSummary>> {
    let params = new HttpParams();
    if (filter.status) params = params.set('status', filter.status);
    if (filter.severity) params = params.set('severity', filter.severity);
    if (filter.fileId) params = params.set('fileId', filter.fileId);
    params = params.set('page', String(filter.page ?? 0));
    params = params.set('pageSize', String(filter.pageSize ?? 20));
    return this.http.get<PagedResult<ExceptionSummary>>(`${this.baseUrl}/exceptions`, { params });
  }

  getException(id: string): Observable<ExceptionDetail> {
    return this.http.get<ExceptionDetail>(`${this.baseUrl}/exceptions/${id}`);
  }

  getTimeline(id: string): Observable<TimelineEvent[]> {
    return this.http.get<TimelineEvent[]>(`${this.baseUrl}/exceptions/${id}/timeline`);
  }

  /** null when the exception has no approval request yet (404) - a normal, expected state. */
  getApprovalRequest(exceptionId: string): Observable<ApprovalRequest | null> {
    return this.http
      .get<ApprovalRequest>(`${this.baseUrl}/exceptions/${exceptionId}/approval-request`)
      .pipe(
        catchError((err: HttpErrorResponse) =>
          err.status === 404 ? of(null) : throwError(() => err),
        ),
      );
  }

  requestApproval(exceptionId: string): Observable<ApprovalRequest> {
    return this.http.post<ApprovalRequest>(
      `${this.baseUrl}/exceptions/${exceptionId}/approval-requests`,
      null,
    );
  }

  decideApproval(
    approvalRequestId: string,
    decision: 'Approve' | 'Reject',
    reason: string | null,
  ): Observable<ApprovalRequest> {
    return this.http.post<ApprovalRequest>(
      `${this.baseUrl}/approvals/${approvalRequestId}/decision`,
      { decision, reason },
      { headers: { 'Idempotency-Key': crypto.randomUUID() } },
    );
  }
}
