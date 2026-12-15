import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi, type Mocked } from 'vitest';
import { DemoViewModel } from './demo-view-model';
import { IngestionApiService } from '../../core/api/ingestion-api.service';
import { OperationsApiService } from '../../core/api/operations-api.service';
import { ExceptionSummary, FileStatus } from '../../core/api/models';

describe('DemoViewModel', () => {
  let ingestionApi: Mocked<IngestionApiService>;
  let operationsApi: Mocked<OperationsApiService>;
  let vm: DemoViewModel;

  const processing: FileStatus = {
    fileId: 'f1',
    externalFileId: 'F-DEMO-1',
    clientId: 'ACME',
    receivedAt: new Date().toISOString(),
    paymentCount: 1,
    clearedCount: 0,
    exceptionCount: 0,
    pendingCount: 1,
    status: 'Processing',
    originalFileArchived: false,
  };

  const complete: FileStatus = {
    ...processing,
    clearedCount: 0,
    exceptionCount: 1,
    pendingCount: 0,
    status: 'Complete',
  };

  const exceptionSummary: ExceptionSummary = {
    exceptionId: 'e1',
    paymentId: 'p1',
    ruleCode: 'CURRENCY',
    severity: 'Medium',
    status: 'Open',
    endToEndId: 'INV-1001',
    creditorIbanMasked: '**000',
    raisedAt: new Date().toISOString(),
  };

  beforeEach(() => {
    const ingestionStub = { uploadFile: vi.fn(), getFileStatus: vi.fn() };
    const operationsStub = { listExceptions: vi.fn() };
    TestBed.configureTestingModule({
      providers: [
        DemoViewModel,
        { provide: IngestionApiService, useValue: ingestionStub },
        { provide: OperationsApiService, useValue: operationsStub },
      ],
    });
    ingestionApi = TestBed.inject(IngestionApiService) as Mocked<IngestionApiService>;
    operationsApi = TestBed.inject(OperationsApiService) as Mocked<OperationsApiService>;
    vm = TestBed.inject(DemoViewModel);
  });

  it('generate produces XML containing the scenario payments and a fresh fileId each time', () => {
    vi.useFakeTimers();
    try {
      vm.generate();
      const firstFileId = vm.generatedFileId();
      const firstXml = vm.generatedXml();
      expect(firstXml).toContain('<PaymentFile');
      expect(firstXml).toContain(firstFileId!);

      vm.selectScenario('currency');
      vi.advanceTimersByTime(1); // fileId is derived from Date.now(); force it to tick
      vm.generate();
      expect(vm.generatedXml()).toContain('currency="JPY"');
      expect(vm.generatedFileId()).not.toBe(firstFileId);
    } finally {
      vi.useRealTimers();
    }
  });

  it('selectScenario resets prior generation/results', () => {
    vm.generate();
    vm.fileStatus.set(complete);
    vm.selectScenario('iban_checksum');
    expect(vm.generatedXml()).toBeNull();
    expect(vm.fileStatus()).toBeNull();
  });

  it('upload does nothing without a generated file', async () => {
    await vm.upload();
    expect(ingestionApi.uploadFile).not.toHaveBeenCalled();
  });

  it('upload polls until Complete, then loads resulting exceptions', async () => {
    vi.useFakeTimers();
    try {
      vm.generate();
      ingestionApi.uploadFile.mockReturnValue(of({ fileId: 'f1' }));
      ingestionApi.getFileStatus.mockReturnValueOnce(of(processing)).mockReturnValueOnce(of(complete));
      operationsApi.listExceptions.mockReturnValue(
        of({ items: [exceptionSummary], page: 0, pageSize: 20, total: 1 }),
      );

      const result = vm.upload();
      await vi.advanceTimersByTimeAsync(1000);
      await result;

      expect(vm.fileStatus()).toEqual(complete);
      expect(vm.resultingExceptions()).toEqual([exceptionSummary]);
      // The crux of the fix: exceptions are looked up by this exact upload's
      // fileId, not guessed at from a general "most recent Open" query - see
      // the ExceptionQueryService fileId filter this relies on.
      expect(operationsApi.listExceptions).toHaveBeenCalledWith(
        expect.objectContaining({ fileId: 'f1' }),
      );
      expect(vm.uploading()).toBe(false);
      expect(vm.polling()).toBe(false);
    } finally {
      vi.useRealTimers();
    }
  });

  it('skips loading exceptions when the file produced none', async () => {
    vm.generate();
    ingestionApi.uploadFile.mockReturnValue(of({ fileId: 'f1' }));
    ingestionApi.getFileStatus.mockReturnValue(of({ ...complete, exceptionCount: 0 }));

    await vm.upload();

    expect(operationsApi.listExceptions).not.toHaveBeenCalled();
    expect(vm.resultingExceptions()).toEqual([]);
  });

  it('surfaces a server-provided error detail on upload failure', async () => {
    vm.generate();
    ingestionApi.uploadFile.mockReturnValue(
      throwError(() => ({ error: { detail: 'Duplicate file' } })),
    );

    await vm.upload();

    expect(vm.error()).toBe('Duplicate file');
  });

  it('stops polling after the max attempts if never Complete', async () => {
    vi.useFakeTimers();
    try {
      vm.generate();
      ingestionApi.uploadFile.mockReturnValue(of({ fileId: 'f1' }));
      ingestionApi.getFileStatus.mockReturnValue(of(processing));

      const result = vm.upload();
      await vi.advanceTimersByTimeAsync(15_000);
      await result;

      expect(vm.error()).toContain('longer than expected');
    } finally {
      vi.useRealTimers();
    }
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });
});
