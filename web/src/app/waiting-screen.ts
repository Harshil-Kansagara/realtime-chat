import { Component, inject } from '@angular/core';
import { ChatStore } from './chat-store';

@Component({
  selector: 'app-waiting-screen',
  template: `
    <section class="waiting" role="status">
      <div class="circles" aria-hidden="true"><i></i><i></i></div>
      <h1>Looking for someone</h1>
      <p>This starts as soon as another person joins.</p>
      <button class="quiet" [disabled]="store.busy()" (click)="store.cancelWaiting()">
        Stop looking
      </button>
    </section>
  `,
  styles: `
    .waiting {
      margin: auto;
      text-align: center;
      padding: 1.5rem;
    }
    h1 {
      margin: 2rem 0 0.5rem;
      letter-spacing: -0.02em;
    }
    p {
      color: var(--muted);
      margin: 0 0 1.75rem;
    }
    .circles {
      display: flex;
      justify-content: center;
    }
    i {
      width: 5.5rem;
      height: 5.5rem;
      border-radius: 50%;
      animation: meet 2.4s ease-in-out infinite alternate;
    }
    i:first-child {
      background: var(--partner);
      --from: -1.5rem;
      --to: 1.4rem;
    }
    i:last-child {
      background: var(--me);
      mix-blend-mode: multiply;
      --from: 1.5rem;
      --to: -1.4rem;
    }
    @keyframes meet {
      from {
        translate: var(--from);
      }
      to {
        translate: var(--to);
      }
    }
    @media (prefers-reduced-motion: reduce) {
      i {
        animation: none;
        translate: var(--to);
      }
    }
  `,
})
export class WaitingScreen {
  protected readonly store = inject(ChatStore);
}
