import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { DevIdentityService } from './core/dev-identity.service';

@Component({
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  selector: 'app-root',
  styleUrl: './app.scss',
  templateUrl: './app.html',
})
export class App {
  readonly identity = inject(DevIdentityService);

  onIdentityChange(event: Event): void {
    this.identity.switchTo((event.target as HTMLSelectElement).value);
  }
}
