import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', redirectTo: 'demo', pathMatch: 'full' },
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
  {
    path: 'demo',
    loadComponent: () =>
      import('./features/demo/demo-page.component').then((m) => m.DemoPageComponent),
  },
];
