import { Component, effect, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DatePipe, DecimalPipe, JsonPipe } from '@angular/common';
import { DetailViewModel } from './detail-view-model';
import { TriagePanelComponent } from './triage-panel.component';

@Component({
  selector: 'app-detail-page',
  imports: [RouterLink, DatePipe, DecimalPipe, JsonPipe, TriagePanelComponent],
  providers: [DetailViewModel],
  templateUrl: './detail-page.component.html',
  styleUrl: './detail-page.component.scss',
})
export class DetailPageComponent {
  readonly id = input.required<string>();
  readonly vm = inject(DetailViewModel);

  constructor() {
    effect(() => {
      void this.vm.load(this.id());
    });
  }
}
