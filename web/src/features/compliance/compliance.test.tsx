// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { DOCUMENTS, FIRST_RECORD, RECORDS, SECOND_RECORD } from '../../../test/findings';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PUMP_CHECK, sideRoutes } from '../../../test/workOrders';
import { saveFile } from '../../shell/saveFile';

// The test browser cannot save a file.
vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;
const items = (all: object[]) => ({ items: all, total: all.length });
const server = (records: object[], more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
  [`GET ${ONE}`]: () => PUMP_CHECK,
  [`GET ${ONE}/history`]: () => items([]),
  [`GET ${ONE}/time-entries`]: () => items([]),
  [`GET ${ONE}/files`]: () => items([]),
  ...sideRoutes(ONE),
  [`GET ${DOCUMENTS}`]: () => items(records),
  ...more,
});
const listOfRecords = async () => within(await screen.findByRole('list', { name: 'Maintenance records' }));

test('every record stays, and the newer one names the one before', async () => {
  const api = server(RECORDS, { [`GET ${DOCUMENTS}/${FIRST_RECORD.id}`]: () => new Response('content', {
    headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': 'attachment; filename=record-1.pdf' },
  }) });
  const { user } = await openApp(PAGE, api);
  const [second, first] = (await listOfRecords()).getAllByRole('listitem');
  expect(second).toHaveTextContent('Follows version 1');
  expect(first).not.toHaveTextContent('Follows');
  expect(screen.getByText(/not an official certificate/)).toBeInTheDocument();
  expect(api.asked(`GET ${DOCUMENTS}`)[0]).toContain(`workOrderId=${PUMP_CHECK.id}`);

  await user.click(screen.getByRole('button', { name: 'Download version 1' }));
  expect(await screen.findByText('The file record-1.pdf was handed to the browser.')).toBeInTheDocument();
  expect(saveFile).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ size: 'content'.length }), 'record-1.pdf');
});

test('a record with content that the person may not see gives the reason instead of a download', async () => {
  await openApp(PAGE, server([{ ...FIRST_RECORD, canOpen: false }]));
  expect((await listOfRecords()).getByText(/^This document holds forms or findings that you may not see/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Download version 1' })).not.toBeInTheDocument();
});

test('a record that is still being made cannot be loaded, and one that failed is asked for again', async () => {
  const waiting = { ...SECOND_RECORD, storedAt: null, size: null };
  const retry = `POST ${DOCUMENTS}/${SECOND_RECORD.id}/retry`;
  let isAsked = false;
  let answer = () => {};
  const gate = new Promise<void>((resolve) => { answer = resolve; });
  const api = server([], {
    [`GET ${DOCUMENTS}`]: () => items([{ ...waiting, canRetry: !isAsked }, FIRST_RECORD]),
    [retry]: async () => {
      await gate;
      isAsked = true;
      return new Response(null, { status: 202 });
    },
  });
  const { user } = await openApp(PAGE, api);
  const again = await screen.findByRole('button', { name: 'Make version 2 again' });
  expect(screen.getByRole('button', { name: 'Download version 1' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Download version 2' })).not.toBeInTheDocument();
  await user.click(again);
  await waitFor(() => expect(again).toHaveAttribute('aria-busy', 'true'));
  answer();
  expect(await screen.findByText('The record is being made. This can take a few minutes.')).toBeInTheDocument();
  expect(api.calls.filter(({ route }) => route === retry)).toHaveLength(1);
  // The button is gone, so the focus goes to the title of the page.
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('without a record the page says nothing about one', async () => {
  const api = server([]);
  await openApp(PAGE, api);
  await waitFor(() => expect(api.asked(`GET ${DOCUMENTS}`)).toHaveLength(1));
  await screen.findByRole('heading', { name: 'Comments' });
  expect(screen.queryByRole('heading', { name: 'Maintenance records' })).not.toBeInTheDocument();
});
