import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { FileStatus } from './models';

/**
 * Talks to Petra.Ingestion.Api, not the Operations API - proxied under
 * /api/files by proxy.conf.json (a different backend service/port than
 * /api/exceptions and /api/approvals, which OperationsApiService talks to).
 */
@Injectable({ providedIn: 'root' })
export class IngestionApiService {
  private readonly http = inject(HttpClient);

  uploadFile(xml: string): Observable<{ fileId: string }> {
    return this.http.post<{ fileId: string }>('/api/files', xml, {
      headers: { 'Content-Type': 'application/xml' },
    });
  }

  getFileStatus(fileId: string): Observable<FileStatus> {
    return this.http.get<FileStatus>(`/api/files/${fileId}`);
  }
}
