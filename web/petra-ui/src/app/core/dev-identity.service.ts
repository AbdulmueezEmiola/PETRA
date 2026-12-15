import { Injectable, signal } from '@angular/core';

export interface DevIdentity {
  user: string;
  role: 'Operator' | 'Approver';
}

const PERSONAS: readonly DevIdentity[] = [
  { user: 'Aisha', role: 'Operator' },
  { user: 'Abdul', role: 'Approver' },
];

const STORAGE_KEY = 'petra.devIdentity';

function loadPersisted(): DevIdentity {
  const stored = localStorage.getItem(STORAGE_KEY);
  const match = PERSONAS.find((p) => p.user === stored);
  return match ?? PERSONAS[0];
}

/**
 * Dev-only stand-in for a real identity provider: the app always acts as
 * one of a fixed pair of personas, sent as X-Dev-User/X-Dev-Role headers by
 * devAuthInterceptor. A real approve/reject flow needs two different users
 * (self-approval is rejected server-side), so this is switchable rather
 * than the single hardcoded identity it replaces - still the same header
 * stub, just not frozen to one user.
 */
@Injectable({ providedIn: 'root' })
export class DevIdentityService {
  readonly current = signal<DevIdentity>(loadPersisted());
  readonly personas = PERSONAS;

  switchTo(user: string): void {
    const persona = PERSONAS.find((p) => p.user === user);
    if (!persona) return;
    this.current.set(persona);
    localStorage.setItem(STORAGE_KEY, persona.user);
  }
}
