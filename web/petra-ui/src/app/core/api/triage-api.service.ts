import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, timeout } from 'rxjs';
import { TriageStatus } from './models';

// Each provider attempt the agent makes is bounded by its own
// PETRA_PROVIDER_TIMEOUT_SECONDS (default 60s), and one triage run can make
// up to three real model calls (classify, draft, critique) plus one retry
// pass - generous enough to cover that without hanging forever if the
// agent service itself is unreachable.
const _TRIAGE_TIMEOUT_MS = 180_000;

/**
 * Talks to the Python triage agent (agents/petra_assistant, FastAPI), not
 * the .NET Operations API - proxied under /triage by proxy.conf.json.
 * startTriage blocks on real model calls and can take anywhere from a few
 * seconds to over a minute depending on the configured provider.
 */
@Injectable({ providedIn: 'root' })
export class TriageApiService {
  private readonly http = inject(HttpClient);

  startTriage(exceptionId: string): Observable<TriageStatus> {
    return this.http
      .post<TriageStatus>(`/triage/${exceptionId}`, null)
      .pipe(timeout(_TRIAGE_TIMEOUT_MS));
  }

  getTriageStatus(exceptionId: string): Observable<TriageStatus> {
    return this.http.get<TriageStatus>(`/triage/${exceptionId}`);
  }
}
