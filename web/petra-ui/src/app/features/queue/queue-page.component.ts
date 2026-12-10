import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DatePipe } from '@angular/common';
import { QueueViewModel } from './queue-view-model';

@Component({
  selector: 'app-queue-page',
  imports: [RouterLink, DatePipe],
  providers: [QueueViewModel],
  templateUrl: './queue-page.component.html',
  styleUrl: './queue-page.component.scss',
})
export class QueuePageComponent implements OnInit {
  readonly vm = inject(QueueViewModel);

  ngOnInit(): void {
    void this.vm.load();
  }
}
