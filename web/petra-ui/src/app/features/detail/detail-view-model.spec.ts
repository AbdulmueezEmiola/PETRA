import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi, type Mocked } from 'vitest';
import { DetailViewModel } from './detail-view-model';
import { OperationsApiService } from '../../core/api/operations-api.service';
import { ExceptionDetail, TimelineEvent } from '../../core/api/models';

describe('DetailViewModel', () => {
  let api: Mocked<OperationsApiService>;
  let vm: DetailViewModel;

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

  const timeline: TimelineEvent[] = [
    { id: 't1', eventType: 'payment.received', occurredAt: new Date().toISOString(), data: {} },
  ];

  beforeEach(() => {
    const apiStub = { getException: vi.fn(), getTimeline: vi.fn() };
    TestBed.configureTestingModule({
      providers: [DetailViewModel, { provide: OperationsApiService, useValue: apiStub }],
    });
    api = TestBed.inject(OperationsApiService) as Mocked<OperationsApiService>;
    vm = TestBed.inject(DetailViewModel);
  });

  it('loads the detail and timeline together', async () => {
    api.getException.mockReturnValue(of(detail));
    api.getTimeline.mockReturnValue(of(timeline));

    await vm.load('e1');

    expect(vm.detail()).toEqual(detail);
    expect(vm.timeline()).toEqual(timeline);
    expect(vm.loading()).toBe(false);
    expect(vm.error()).toBeNull();
  });

  it('sets error and clears data on failure', async () => {
    api.getException.mockReturnValue(throwError(() => new Error('not found')));
    api.getTimeline.mockReturnValue(of(timeline));

    await vm.load('missing');

    expect(vm.error()).toBe('not found');
    expect(vm.detail()).toBeNull();
    expect(vm.timeline()).toEqual([]);
  });

  it('reload re-fetches the last loaded id', async () => {
    api.getException.mockReturnValue(of(detail));
    api.getTimeline.mockReturnValue(of(timeline));

    await vm.load('e1');
    vm.reload();
    await Promise.resolve();

    expect(api.getException).toHaveBeenCalledTimes(2);
    expect(api.getException).toHaveBeenCalledWith('e1');
  });
});
