import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ExceptionDetail, ExceptionSummary, PagedResult, TimelineEvent } from './models';

@Injectable({ providedIn: 'root' })
export class OperationsApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api';

  listExceptions(filter: {
    status?: string;
    severity?: string;
    page?: number;
    pageSize?: number;
  }): Observable<PagedResult<ExceptionSummary>> {
    let params = new HttpParams();
    if (filter.status) params = params.set('status', filter.status);
    if (filter.severity) params = params.set('severity', filter.severity);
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
}
