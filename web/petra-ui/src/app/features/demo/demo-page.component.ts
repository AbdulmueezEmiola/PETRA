import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DemoViewModel } from './demo-view-model';

@Component({
  selector: 'app-demo-page',
  imports: [RouterLink],
  providers: [DemoViewModel],
  templateUrl: './demo-page.component.html',
  styleUrl: './demo-page.component.scss',
})
export class DemoPageComponent {
  readonly vm = inject(DemoViewModel);

  onScenarioChange(event: Event): void {
    this.vm.selectScenario((event.target as HTMLSelectElement).value);
  }
}
