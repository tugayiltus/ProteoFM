import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { answered, DRY, inspectionServer, LEAKING } from '../../../test/inspections';
import { CAUSE, LEAKS } from '../../../test/procedures';
import { ApiError } from '../../api/client';
import type { Answer } from '../procedures/answers';
import { AnswerQueue, TYPING_PAUSE_MS } from './answerQueue';
import type { InspectionDetails } from './inspections';

const LOST = new TypeError('Failed to fetch');
const CONFLICT = new ApiError(409, 'version.conflict');
const text = (value: string): Answer => ({ type: 'text', fieldId: CAUSE, value });
const detailsWith = (...answers: ReturnType<typeof answered>[]) => inspectionServer({ answers }).details();

const save = vi.fn<(fieldId: string, version: number, answer: Answer | null) => Promise<InspectionDetails>>();
const read = vi.fn<() => Promise<InspectionDetails>>();

beforeEach(() => {
  vi.useFakeTimers();
  save.mockReset();
  read.mockReset();
});

afterEach(() => {
  vi.useRealTimers();
});

const wait = (time = 0) => vi.advanceTimersByTimeAsync(time);
const newQueue = () => new AnswerQueue({ save, read });

test('typing waits for a pause, and only the last text is sent', async () => {
  save.mockResolvedValue(detailsWith(answered(text('At the seal'))));
  const queue = newQueue();
  queue.change(CAUSE, text('At'), 0, TYPING_PAUSE_MS);
  await wait(TYPING_PAUSE_MS - 1);
  queue.change(CAUSE, text('At the seal'), 0, TYPING_PAUSE_MS);
  await wait(TYPING_PAUSE_MS - 1);
  expect(save).not.toHaveBeenCalled();
  expect(queue.read()[CAUSE]?.state).toBe('waiting');
  await wait(1);
  expect(save.mock.calls).toEqual([[CAUSE, 0, text('At the seal')]]);
  expect(queue.read()).toEqual({});
});

test('an answer that is given while the one before is on its way follows with the new version', async () => {
  let finish: (details: InspectionDetails) => void = () => undefined;
  save.mockImplementationOnce(() => new Promise((resolve) => { finish = resolve; }));
  save.mockResolvedValueOnce(detailsWith(answered(DRY, 2)));
  const queue = newQueue();
  queue.change(LEAKS, LEAKING, 0);
  await wait();
  queue.change(LEAKS, DRY, 0);
  await wait();
  expect(save).toHaveBeenCalledTimes(1);
  finish(detailsWith(answered(LEAKING, 1)));
  await wait();
  expect(save.mock.calls).toEqual([[LEAKS, 0, LEAKING], [LEAKS, 1, DRY]]);
  expect(queue.read()).toEqual({});
});

test('after a lost connection the answer stays and goes out again with the same version', async () => {
  save.mockRejectedValueOnce(LOST);
  save.mockResolvedValueOnce(detailsWith(answered(LEAKING)));
  const queue = newQueue();
  queue.change(LEAKS, LEAKING, 0);
  await wait();
  expect(queue.read()[LEAKS]).toMatchObject({ state: 'failed', answer: LEAKING, error: LOST });
  queue.retryAll();
  await wait();
  expect(save.mock.calls).toEqual([[LEAKS, 0, LEAKING], [LEAKS, 0, LEAKING]]);
  expect(queue.read()).toEqual({});
});

test('the own answer that arrived without a reply is no answer of somebody else', async () => {
  save.mockRejectedValueOnce(LOST);
  save.mockRejectedValueOnce(CONFLICT);
  save.mockResolvedValueOnce(detailsWith(answered(DRY, 2)));
  read.mockResolvedValue(detailsWith(answered(LEAKING)));
  const queue = newQueue();
  queue.change(LEAKS, LEAKING, 0);
  await wait();
  queue.change(LEAKS, DRY, 0);
  await wait();
  expect(save.mock.calls).toEqual([[LEAKS, 0, LEAKING], [LEAKS, 0, DRY], [LEAKS, 1, DRY]]);
  expect(queue.read()).toEqual({});
});

test('an answer of somebody else waits for the decision of the person', async () => {
  save.mockRejectedValueOnce(CONFLICT);
  save.mockResolvedValueOnce(detailsWith(answered(LEAKING, 2)));
  read.mockResolvedValue(detailsWith(answered(DRY)));
  const queue = newQueue();
  queue.change(LEAKS, LEAKING, 0);
  await wait();
  expect(queue.read()[LEAKS]?.state).toBe('conflict');
  queue.retryAll();
  queue.retry(LEAKS);
  await wait();
  expect(save).toHaveBeenCalledTimes(1);
  queue.keepMine(LEAKS, 1);
  await wait();
  expect(save).toHaveBeenLastCalledWith(LEAKS, 1, LEAKING);
  expect(queue.read()).toEqual({});
});

test('a refused answer is not sent again by itself, and a changed one is', async () => {
  save.mockRejectedValueOnce(new ApiError(400, 'validation.failed'));
  save.mockResolvedValueOnce(detailsWith(answered(text('Seal'))));
  const queue = newQueue();
  queue.change(CAUSE, text('S'), 0);
  await wait();
  queue.retryAll();
  await wait();
  expect(save).toHaveBeenCalledTimes(1);
  queue.change(CAUSE, text('Seal'), 0);
  await wait();
  expect(queue.read()).toEqual({});
});

test('the answer to a question that is gone is given up', async () => {
  save.mockRejectedValueOnce(new ApiError(409, 'inspection.hidden_field'));
  // Nothing leaks, so nobody asks where.
  read.mockResolvedValue(detailsWith(answered(DRY)));
  const queue = newQueue();
  queue.change(CAUSE, text('Seal'), 0);
  await wait();
  expect(queue.read()).toEqual({});
});

test('taking back what was never sent asks the server nothing', async () => {
  const queue = newQueue();
  queue.change(CAUSE, text('S'), 0, TYPING_PAUSE_MS);
  queue.change(CAUSE, null, 0, TYPING_PAUSE_MS);
  await wait(TYPING_PAUSE_MS);
  expect(save).not.toHaveBeenCalled();
  expect(queue.read()).toEqual({});
});

test('what the tab kept is sent, and a newer answer is not replaced by it', async () => {
  save.mockResolvedValue(detailsWith(answered(text('New'))));
  const queue = newQueue();
  queue.change(CAUSE, text('New'), 0, TYPING_PAUSE_MS);
  queue.restore({ [CAUSE]: { answer: text('Old'), version: 0, unconfirmed: [] }, [LEAKS]: { answer: DRY, version: 0, unconfirmed: [] } });
  await wait();
  expect(save.mock.calls).toEqual([[LEAKS, 0, DRY]]);
  expect(queue.read()[CAUSE]?.answer).toEqual(text('New'));
});
