import { DatePipe } from '@angular/common';
import { Component, ElementRef, afterRenderEffect, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ChatStore } from './chat-store';

@Component({
  selector: 'app-chat-screen',
  imports: [DatePipe, FormsModule],
  template: `
    @if (store.room(); as room) {
      <header>
        <div>
          <h1>{{ room.partnerName }}</h1>
          <p>
            @if (room.sharedInterests.length) {
              You both like {{ room.sharedInterests.join(', ') }}
            } @else {
              No interests in common yet
            }
          </p>
        </div>
        @if (!store.endedBecause()) {
          <button class="quiet" [disabled]="store.busy()" (click)="store.leave()">End chat</button>
        }
      </header>

      <div class="log" #log role="log" aria-label="Messages" tabindex="0">
        @for (line of store.lines(); track line.clientMessageId) {
          <div class="line" [class.mine]="line.mine">
            <p>{{ line.text }}</p>
            @if (line.failed) {
              <button class="retry" (click)="store.retry(line)">Not sent. Try again</button>
            } @else {
              <time>{{ line.id ? (line.sentAt | date: 'HH:mm') : 'Sending' }}</time>
            }
          </div>
        } @empty {
          <p class="empty">Say hello to {{ room.partnerName }}.</p>
        }
        @if (store.partnerTyping()) {
          <p class="typing">{{ room.partnerName }} is typing</p>
        }
      </div>

      @if (store.endedBecause(); as reason) {
        <footer class="ended" role="status">
          <p>{{ reason }}</p>
          <button class="quiet" (click)="store.goHome()">Change interests</button>
          <button class="primary" [disabled]="store.busy()" (click)="store.next()">
            Find someone new
          </button>
        </footer>
      } @else {
        <form (ngSubmit)="send()">
          <input
            name="draft"
            aria-label="Message"
            placeholder="Write a message"
            autocomplete="off"
            maxlength="1000"
            [(ngModel)]="draft"
            (input)="store.notifyTyping()"
          />
          <button class="primary" [disabled]="!store.canSend() || !draft().trim()">Send</button>
        </form>
      }
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      flex: 1;
      min-height: 0;
      width: 100%;
      max-width: 44rem;
      margin: 0 auto;
    }
    header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 1rem;
      padding: 1rem 1.25rem;
      border-bottom: 1px solid var(--line);
    }
    h1 {
      margin: 0;
      font-size: 1.25rem;
      overflow-wrap: anywhere;
    }
    header p {
      margin: 0.15rem 0 0;
      color: var(--muted);
      font-size: 0.925rem;
    }
    .log {
      flex: 1;
      overflow-y: auto;
      padding: 1.25rem;
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }
    .line {
      max-width: 78%;
      align-self: flex-start;
    }
    .line p {
      margin: 0;
      padding: 0.65rem 0.95rem;
      border-radius: 1.1rem 1.1rem 1.1rem 0.3rem;
      background: var(--surface);
      overflow-wrap: anywhere;
      white-space: pre-wrap;
    }
    .line.mine {
      align-self: flex-end;
      text-align: right;
    }
    .line.mine p {
      background: var(--partner);
      color: #fff;
      border-radius: 1.1rem 1.1rem 0.3rem;
      text-align: left;
    }
    time {
      font-size: 0.75rem;
      color: var(--muted);
      padding: 0.2rem 0.4rem 0;
      display: inline-block;
    }
    .retry {
      background: none;
      color: var(--error);
      padding: 0.25rem 0.4rem;
      font-size: 0.8rem;
      text-decoration: underline;
    }
    .empty,
    .typing {
      color: var(--muted);
    }
    .empty {
      margin: auto;
    }
    .typing {
      margin: 0;
      font-size: 0.875rem;
    }
    form,
    .ended {
      display: flex;
      gap: 0.6rem;
      padding: 0.9rem 1.25rem 1.25rem;
      border-top: 1px solid var(--line);
    }
    form input {
      flex: 1;
      min-width: 0;
    }
    .ended {
      flex-wrap: wrap;
      align-items: center;
    }
    .ended p {
      margin: 0;
      flex: 1 1 12rem;
    }
  `,
})
export class ChatScreen {
  protected readonly store = inject(ChatStore);
  protected readonly draft = signal('');
  private readonly log = viewChild<ElementRef<HTMLElement>>('log');

  constructor() {
    afterRenderEffect(() => {
      this.store.lines();
      this.store.partnerTyping();
      const log = this.log()?.nativeElement;
      log?.scrollTo({ top: log.scrollHeight });
    });
  }

  protected send(): void {
    const text = this.draft().trim();
    if (text && this.store.canSend()) {
      this.draft.set('');
      void this.store.send(text);
    }
  }
}
