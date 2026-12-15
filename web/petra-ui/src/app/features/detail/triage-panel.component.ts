import { Component, inject, input, signal, effect } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { DevIdentityService } from '../../core/dev-identity.service';
import { TriagePanelViewModel } from './triage-panel-view-model';

@Component({
  selector: 'app-triage-panel',
  imports: [DatePipe, DecimalPipe],
  providers: [TriagePanelViewModel],
  templateUrl: './triage-panel.component.html',
  styleUrl: './triage-panel.component.scss',
})
export class TriagePanelComponent {
  readonly exceptionId = input.required<string>();
  readonly vm = inject(TriagePanelViewModel);
  readonly identity = inject(DevIdentityService);

  readonly decisionReason = signal('');

  constructor() {
    effect(() => {
      void this.vm.load(this.exceptionId());
    });
  }

  onReasonInput(event: Event): void {
    this.decisionReason.set((event.target as HTMLTextAreaElement).value);
  }

  async decide(decision: 'Approve' | 'Reject'): Promise<void> {
    await this.vm.decide(decision, this.decisionReason());
    this.decisionReason.set('');
  }
}
