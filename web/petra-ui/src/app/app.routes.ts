import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', redirectTo: 'queue', pathMatch: 'full' },
  {
    path: 'queue',
    loadComponent: () =>
      import('./features/queue/queue-page.component').then((m) => m.QueuePageComponent),
  },
  {
    path: 'exceptions/:id',
    loadComponent: () =>
      import('./features/detail/detail-page.component').then((m) => m.DetailPageComponent),
  },
];
