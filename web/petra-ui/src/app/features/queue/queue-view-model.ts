import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ExceptionSummary } from '../../core/api/models';
import { OperationsApiService } from '../../core/api/operations-api.service';

@Injectable()
export class QueueViewModel {
  private readonly api = inject(OperationsApiService);

  // Data
  readonly items = signal<ExceptionSummary[]>([]);
  readonly total = signal(0);

  // Paging
  readonly page = signal(0);
  readonly pageSize = signal(20);
  readonly totalPages = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize())));

  // Filters
  readonly severityFilter = signal<string | null>(null);
  readonly statusFilter = signal<string | null>(null);

  // UI state
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly lastLoadedAt = signal<Date | null>(null);

  readonly now = signal(Date.now());

  // The "stale" state: the data is older than 60 seconds and not currently loading.
  readonly isStale = computed(() => {
    const at = this.lastLoadedAt();
    if (!at || this.loading()) return false;
    return this.now() - at.getTime() > 60_000;
  });

  // The "empty" state: loaded, no error, no items.
  readonly isEmpty = computed(
    () =>
      !this.loading() && !this.error() && this.lastLoadedAt() !== null && this.items().length === 0,
  );

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await firstValueFrom(
        this.api.listExceptions({
          severity: this.severityFilter() ?? undefined,
          status: this.statusFilter() ?? undefined,
          page: this.page(),
          pageSize: this.pageSize(),
        }),
      );
      this.items.set(result.items);
      this.total.set(result.total);
      this.lastLoadedAt.set(new Date());
    } catch (err: unknown) {
      this.error.set(err instanceof Error ? err.message : 'Failed to load exceptions.');
    } finally {
      this.loading.set(false);
    }
  }

  setSeverity(value: string | null): void {
    this.severityFilter.set(value);
    this.page.set(0);
    void this.load();
  }

  setStatus(value: string | null): void {
    this.statusFilter.set(value);
    this.page.set(0);
    void this.load();
  }

  nextPage(): void {
    if (this.page() + 1 >= this.totalPages()) return;
    this.page.update((p) => p + 1);
    void this.load();
  }

  prevPage(): void {
    if (this.page() === 0) return;
    this.page.update((p) => p - 1);
    void this.load();
  }

  reload(): void {
    void this.load();
  }
}
