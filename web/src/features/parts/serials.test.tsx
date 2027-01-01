// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { onParts, SERIAL_OUT, SMALL_SEAL, STOCK } from '../../../test/parts';
import { account } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';

const SERIALS = `GET ${STOCK}/serials`;
const PAGE = `/parts/${SMALL_SEAL.id}?tab=serials`;

const BACK = { ...SERIAL_OUT, id: SMALL_SEAL.id, serial: 'SN-0900', workOrderId: null, workOrderNumber: null, returnedAt: '2026-12-26T09:00:00Z' };

const history = (more: Record<string, Handler | Reply> = {}) => onParts(new FakeApi({
  'GET /me': account({ permissions: (['ViewStock', 'ViewWorkOrders'] as const).map((permission) => ({ permission, facilityIds: null })) }),
})).on({ [SERIALS]: () => ({ items: [SERIAL_OUT, BACK], total: 2 }), ...more });

test('the history of a part says which work took which number and what came back', async () => {
  const server = history();
  await openApp(PAGE, server);
  const taken = await rowOf(SERIAL_OUT.serial);
  expect(taken.getByRole('link', { name: SERIAL_OUT.workOrderNumber ?? '' })).toHaveAttribute('href', `/work-orders/${SERIAL_OUT.workOrderId}`);
  expect(taken.getByText('With the work')).toBeVisible();
  const back = await rowOf(BACK.serial);
  expect(back.queryByRole('link')).toBeNull();
  expect(back.queryByText('With the work')).toBeNull();
  expect(server.asked(SERIALS)[0]).toContain(`partId=${SMALL_SEAL.id}`);
  expect(server.asked(SERIALS)[0]).not.toContain('isOut');
});

test('a number and the pieces that are still out can be found', async () => {
  const server = history();
  const { user } = await openApp(PAGE, server);
  const state = await screen.findByRole('combobox', { name: 'Where it is' });
  await user.click(state);
  await user.click(await listOf(state).findByRole('option', { name: 'With the work', hidden: true }));
  await waitFor(() => expect(server.asked(SERIALS).at(-1)).toContain('isOut=true'));
  await user.type(screen.getByRole('searchbox', { name: 'Find a serial number' }), 'SN-1001');
  await waitFor(() => expect(server.asked(SERIALS).at(-1)).toContain('serial=SN-1001'));
});

test('the filters of the numbers do not follow into another section', async () => {
  const server = history();
  const { user } = await openApp(`${PAGE}&serials=back&search=SN-0900`, server);
  await rowOf(BACK.serial);
  expect(server.asked(SERIALS)[0]).toContain('isOut=false');
  await user.click(within(screen.getByRole('tablist')).getByRole('tab', { name: 'Details' }));
  await user.click(screen.getByRole('tab', { name: 'Serial numbers' }));
  expect(await screen.findByRole('searchbox', { name: 'Find a serial number' })).toHaveValue('');
});

test('a part without numbered pieces says so', async () => {
  await openApp(PAGE, history({ [SERIALS]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByRole('heading', { name: 'There is nothing here yet.' })).toBeVisible();
});
