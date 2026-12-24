import { Component, inject } from '@angular/core';
import { ChatScreen } from './chat-screen';
import { ChatStore } from './chat-store';
import { StartScreen } from './start-screen';
import { WaitingScreen } from './waiting-screen';

@Component({
  selector: 'app-root',
  imports: [ChatScreen, StartScreen, WaitingScreen],
  template: `
    @if (!store.online()) {
      <p class="banner" role="status">You are offline. Reconnecting.</p>
    }
    @if (store.error(); as error) {
      <p class="banner error" role="alert">{{ error }}</p>
    }
    <main>
      @switch (store.screen()) {
        @case ('start') {
          <app-start-screen />
        }
        @case ('waiting') {
          <app-waiting-screen />
        }
        @case ('chat') {
          <app-chat-screen />
        }
      }
    </main>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      height: 100dvh;
    }
    main {
      flex: 1;
      min-height: 0;
      display: flex;
      overflow-y: auto;
    }
    app-start-screen,
    app-waiting-screen {
      margin: auto;
    }
    .banner {
      margin: 0;
      padding: 0.6rem 1.25rem;
      text-align: center;
      background: var(--ink);
      color: var(--surface);
    }
    .error {
      background: var(--error);
    }
  `,
})
export class App {
  protected readonly store = inject(ChatStore);

  constructor() {
    void this.store.restore();
  }
}
