import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi, type Mocked } from 'vitest';
import { QueueViewModel } from './queue-view-model';
import { OperationsApiService } from '../../core/api/operations-api.service';

describe('QueueViewModel', () => {
  let api: Mocked<OperationsApiService>;
  let vm: QueueViewModel;

  beforeEach(() => {
    const apiStub = {
      listExceptions: vi.fn(),
    };
    TestBed.configureTestingModule({
      providers: [QueueViewModel, { provide: OperationsApiService, useValue: apiStub }],
    });
    api = TestBed.inject(OperationsApiService) as Mocked<OperationsApiService>;
    vm = TestBed.inject(QueueViewModel);
  });

  it('loads items and total', async () => {
    api.listExceptions.mockReturnValue(
      of({ items: [{ exceptionId: '1' } as any], page: 0, pageSize: 20, total: 1 }),
    );
    await vm.load();
    expect(vm.items().length).toBe(1);
    expect(vm.total()).toBe(1);
    expect(vm.loading()).toBe(false);
    expect(vm.error()).toBeNull();
  });

  it('sets error on failure', async () => {
    api.listExceptions.mockReturnValue(throwError(() => new Error('boom')));
    await vm.load();
    expect(vm.error()).toBe('boom');
    expect(vm.items()).toEqual([]);
  });

  it('resets page to 0 on filter change', async () => {
    api.listExceptions.mockReturnValue(of({ items: [], page: 0, pageSize: 20, total: 0 }));
    vm.page.set(3);
    vm.setSeverity('High');
    expect(vm.page()).toBe(0);
    expect(vm.severityFilter()).toBe('High');
  });

  it('isEmpty is true only after a successful empty load', async () => {
    api.listExceptions.mockReturnValue(of({ items: [], page: 0, pageSize: 20, total: 0 }));
    expect(vm.isEmpty()).toBe(false); // no load yet
    await vm.load();
    expect(vm.isEmpty()).toBe(true); // loaded, empty
  });
});
