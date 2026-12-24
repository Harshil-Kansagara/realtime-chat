import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ChatStore } from './chat-store';

const SUGGESTIONS = [
  'music',
  'travel',
  'cricket',
  'films',
  'cooking',
  'chess',
  'photography',
  'coding',
];
const MAX_INTERESTS = 5;

@Component({
  selector: 'app-start-screen',
  imports: [FormsModule],
  template: `
    <form class="start" (ngSubmit)="submit()">
      <h1>Talk to someone who gets it</h1>
      <p class="lead">Pick what you like. We look for one person who likes it too.</p>

      <label for="name">Your name</label>
      <input
        id="name"
        name="name"
        [(ngModel)]="name"
        maxlength="30"
        autocomplete="nickname"
        required
      />

      <fieldset>
        <legend>
          Interests <span>up to {{ max }}</span>
        </legend>
        <div class="chips">
          @for (interest of suggestions; track interest) {
            <button
              type="button"
              class="chip"
              [attr.aria-pressed]="chosen().includes(interest)"
              [disabled]="!chosen().includes(interest) && chosen().length === max"
              (click)="toggle(interest)"
            >
              {{ interest }}
            </button>
          }
        </div>
      </fieldset>

      <button class="primary" [disabled]="store.busy() || !name().trim()">Find someone</button>
      <p class="note">No account needed. Nobody sees more than your name and shared interests.</p>
    </form>
  `,
  styles: `
    .start {
      max-width: 27rem;
      margin: auto;
      padding: 1.5rem;
    }
    h1 {
      margin: 0;
      font-size: clamp(2rem, 7vw, 2.75rem);
      line-height: 1.05;
      letter-spacing: -0.03em;
      text-wrap: balance;
    }
    .lead {
      margin: 0.9rem 0 2rem;
      color: var(--muted);
      font-size: 1.1rem;
    }
    label,
    legend {
      font-weight: 600;
      margin-bottom: 0.5rem;
      display: block;
    }
    legend {
      padding: 0;
    }
    legend span {
      color: var(--muted);
      font-weight: 400;
      margin-left: 0.25rem;
    }
    input {
      width: 100%;
    }
    fieldset {
      border: 0;
      padding: 0;
      margin: 1.5rem 0 2rem;
    }
    .chips {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
    }
    .chip {
      background: var(--surface);
      border: 1px solid var(--line);
      color: var(--ink);
      padding: 0.5rem 0.9rem;
      border-radius: 2rem;
    }
    .chip[aria-pressed='true'] {
      background: var(--ink);
      border-color: var(--ink);
      color: var(--surface);
    }
    .primary {
      width: 100%;
    }
    .note {
      color: var(--muted);
      font-size: 0.875rem;
      margin: 1rem 0 0;
    }
  `,
})
export class StartScreen {
  protected readonly store = inject(ChatStore);
  protected readonly suggestions = SUGGESTIONS;
  protected readonly max = MAX_INTERESTS;
  protected readonly name = signal('');
  protected readonly chosen = signal<string[]>([]);

  protected toggle(interest: string): void {
    this.chosen.update((all) =>
      all.includes(interest) ? all.filter((i) => i !== interest) : [...all, interest],
    );
  }

  protected submit(): void {
    if (this.name().trim()) {
      void this.store.start(this.name(), this.chosen());
    }
  }
}
