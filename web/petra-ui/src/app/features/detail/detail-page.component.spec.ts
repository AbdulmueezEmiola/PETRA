import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { describe, expect, it, vi, type Mocked } from 'vitest';
import { DetailPageComponent } from './detail-page.component';
import { OperationsApiService } from '../../core/api/operations-api.service';
import { TriageApiService } from '../../core/api/triage-api.service';
import { ExceptionDetail } from '../../core/api/models';

describe('DetailPageComponent', () => {
  function setup(api: Mocked<OperationsApiService>, id = 'e1') {
    const triageStub = { getTriageStatus: vi.fn(() => of({ status: 'in_progress' as const })) };
    TestBed.configureTestingModule({
      imports: [DetailPageComponent],
      providers: [
        provideRouter([]),
        { provide: OperationsApiService, useValue: api },
        { provide: TriageApiService, useValue: triageStub },
      ],
    });
    const fixture = TestBed.createComponent(DetailPageComponent);
    fixture.componentRef.setInput('id', id);
    fixture.detectChanges();
    return fixture;
  }

  const detail: ExceptionDetail = {
    exceptionId: 'e1',
    paymentId: 'p1',
    ruleCode: 'IBAN_CHECKSUM',
    severity: 'High',
    status: 'Open',
    message: 'IBAN checksum failed',
    raisedAt: new Date().toISOString(),
    payment: {
      endToEndId: 'INV-1',
      debtorIban: 'DE89370400440532013000',
      creditorIban: 'FR1420041010050500013M02606',
      amount: 100,
      currency: 'EUR',
      valueDate: '2026-01-01',
      status: 'Received',
    },
    ledger: [],
    rowVersion: 'AAAAAAAAB9E=',
  };

  it('shows the loading state before the API responds', () => {
    const apiStub = { getException: vi.fn(() => of(detail)), getTimeline: vi.fn(() => of([])), getApprovalRequest: vi.fn(() => of(null)) };
    const fixture = setup(apiStub as unknown as Mocked<OperationsApiService>);
    expect(fixture.nativeElement.textContent).toContain('Loading exception');
  });

  it('shows the full (unmasked) creditor IBAN once loaded', async () => {
    const apiStub = { getException: vi.fn(() => of(detail)), getTimeline: vi.fn(() => of([])), getApprovalRequest: vi.fn(() => of(null)) };
    const fixture = setup(apiStub as unknown as Mocked<OperationsApiService>);
    await fixture.componentInstance.vm.load('e1');
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('FR1420041010050500013M02606');
  });

  it('shows an error with a retry button on failure', async () => {
    const apiStub = {
      getException: vi.fn(() => throwError(() => new Error('boom'))),
      getTimeline: vi.fn(() => of([])),
      getApprovalRequest: vi.fn(() => of(null)),
    };
    const fixture = setup(apiStub as unknown as Mocked<OperationsApiService>);
    await fixture.componentInstance.vm.load('e1');
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('boom');
    expect(fixture.nativeElement.querySelector('button')).not.toBeNull();
  });
});
