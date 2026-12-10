import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi, type Mocked } from 'vitest';
import { QueuePageComponent } from './queue-page.component';
import { OperationsApiService } from '../../core/api/operations-api.service';

describe('QueuePageComponent', () => {
  function setup(api: Mocked<OperationsApiService>) {
    TestBed.configureTestingModule({
      imports: [QueuePageComponent],
      providers: [provideRouter([]), { provide: OperationsApiService, useValue: api }],
    });
    const fixture = TestBed.createComponent(QueuePageComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('shows the empty state when there are no items', async () => {
    const apiStub = { listExceptions: vi.fn() };
    apiStub.listExceptions.mockReturnValue(of({ items: [], page: 0, pageSize: 20, total: 0 }));
    const api = apiStub as unknown as Mocked<OperationsApiService>;
    const fixture = setup(api);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('No exceptions match');
  });

  it('shows the table with masked IBANs when there are items', async () => {
    const apiStub = { listExceptions: vi.fn() };
    apiStub.listExceptions.mockReturnValue(
      of({
        items: [
          {
            exceptionId: 'e1',
            paymentId: 'p1',
            ruleCode: 'IBAN_CHECKSUM',
            severity: 'High',
            status: 'Open',
            endToEndId: 'INV-1',
            creditorIbanMasked: 'DE89************3000',
            raisedAt: new Date().toISOString(),
          },
        ],
        page: 0,
        pageSize: 20,
        total: 1,
      }),
    );
    const api = apiStub as unknown as Mocked<OperationsApiService>;
    const fixture = setup(api);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('table')).not.toBeNull();
    expect(fixture.nativeElement.textContent).toContain('DE89************3000');
  });
});
