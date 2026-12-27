import { act } from '@testing-library/react';

interface Signal { kind: 'Position' | 'Closed' | 'Alive' | 'Ended'; conversationId?: string; lastSequence?: number; readSequence?: number }

/** Stands for the live connection of the browser. It says only what the test lets it say. */
export class FakeEventSource {
  static readonly CLOSED = 2;
  static instances: FakeEventSource[] = [];
  readyState = 1;
  onmessage: ((event: { data: string }) => void) | null = null;
  onerror: (() => void) | null = null;

  constructor(readonly url: string) {
    FakeEventSource.instances.push(this);
  }

  close() {
    this.readyState = FakeEventSource.CLOSED;
  }
}

/** The connection that the app holds at the moment. */
export function connection() {
  const [last] = FakeEventSource.instances.slice(-1);
  if (!last) {
    throw new Error('The app holds no live connection');
  }

  return last;
}

/** Lets the server say these lines, one after another. */
export const say = (...signals: Signal[]) => act(() => signals.forEach((signal) => connection().onmessage?.({ data: JSON.stringify(signal) })));

/** Interrupts the connection. The browser tries again by itself, unless the server has refused. */
export const interrupt = (isRefused = false) => act(() => {
  const source = connection();
  source.readyState = isRefused ? FakeEventSource.CLOSED : 0;
  source.onerror?.();
});
