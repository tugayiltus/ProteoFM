// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { CATEGORIES, PUMP } from '../../../test/categories';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { galleryServer } from '../../../test/gallery';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { CHECKS, FORM, NEW_ROUND, OLD_ROUND, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { chooseAction, chooseEntry, listOf, rowOf } from '../../../test/queries';
import { WORK_TYPES } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${PROCEDURES}/${PUMP_ROUND.id}`;
const PAGE = `/procedures/${PUMP_ROUND.id}`;

const WRITER = account({ permissions: WHOLE_ORGANIZATION });
const READER = account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds: null }] });

const library = (more: Record<string, Handler | Reply> = {}, person = WRITER) => new FakeApi({
  'GET /me': person,
  ...procedureServer().routes,
  ...galleryServer().routes,
  [`GET ${PROCEDURES}`]: () => ({ items: [PUMP_ROUND, OLD_ROUND], total: 2 }),
  [`GET ${ORG}/asset-categories`]: () => ({ items: CATEGORIES, total: CATEGORIES.length }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  ...more,
});

test('the list shows code, state and version, so that two procedures with the same title can be told apart', async () => {
  await openApp('/procedures', library({ [`GET ${PROCEDURES}`]: () => ({ items: [PUMP_ROUND, NEW_ROUND, OLD_ROUND], total: 3 }) }));
  const published = within((await screen.findByText('PMP-1')).closest('tr') as HTMLElement);
  const draft = within(screen.getByText('PMP-2').closest('tr') as HTMLElement);
  expect(published.getByText('Pump round')).toBeInTheDocument();
  expect(published.getByText('Published')).toBeInTheDocument();
  expect(draft.getByText('Pump round')).toBeInTheDocument();
  expect(draft.getByText('Draft')).toBeInTheDocument();
  expect((await rowOf('Old round')).getByText('Archived')).toBeInTheDocument();
});

test('the search and the filters of the address go to the server', async () => {
  const server = library();
  await openApp('/procedures?search=pump&state=Published&sector=Industry&subSector=Water', server);
  await rowOf('Pump round');
  expect(server.asked(`GET ${PROCEDURES}`)).toEqual(['search=pump&active=true&published=true&sector=Industry&subSector=Water&page=1&pageSize=25']);
});

test('a category chosen as a filter keeps the focus, also while the server has not named it yet', async () => {
  const server = library({ [`GET ${ORG}/asset-categories/${PUMP.id}`]: () => new Promise<Reply>(() => undefined) });
  const { user, address } = await openApp('/procedures', server);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Category/ }), PUMP.name);
  await waitFor(() => expect(address()).toBe(`/procedures?category=${PUMP.id}`));
});

test('a procedure is archived after one question, with the version that the person saw', async () => {
  const server = library();
  const { user } = await openApp('/procedures', server);
  await chooseAction(user, 'Pump round', 'Archive');
  const question = await screen.findByRole('alertdialog', { name: 'Archive Pump round?' });
  expect(server.sent(`POST ${ONE}/archive`)).toEqual([]);
  await user.click(within(question).getByRole('button', { name: 'Archive' }));
  expect(await screen.findByText('The procedure is archived.')).toBeInTheDocument();
  expect(server.sent(`POST ${ONE}/archive`)).toEqual([{ version: 7 }]);
});

test('a refused step says why, and can be asked for again', async () => {
  let tries = 0;
  const server = library({ [`POST ${ONE}/archive`]: () => (++tries === 1 ? problem(409, 'version.conflict') : { ...PUMP_ROUND, isActive: false }) });
  const { user } = await openApp('/procedures', server);
  for (const outcome of ['refused', 'done']) {
    await chooseAction(user, 'Pump round', 'Archive');
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Archive' }));
    if (outcome === 'refused') {
      await expectAlert('Someone else has changed this in the meantime.');
    }
  }

  expect(await screen.findByText('The procedure is archived.')).toBeInTheDocument();
});

test('a refusal can be closed', async () => {
  const server = library({ [`POST ${ONE}/archive`]: () => problem(403, 'auth.forbidden') });
  const { user } = await openApp('/procedures', server);
  await chooseAction(user, 'Pump round', 'Archive');
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Archive' }));
  await expectAlert('You are not allowed to do this.');
  await user.click(screen.getByRole('button', { name: 'Close' }));
  await waitFor(() => expect(alertText()).toBe(''));
});

test('a copy gets its own code and only the form, and its page opens', async () => {
  const server = library({
    [`POST ${ONE}/copy`]: () => Response.json(NEW_ROUND, { status: 201 }),
    ...procedureServer({ item: NEW_ROUND }).routes,
    [`GET ${PROCEDURES}`]: () => ({ items: [PUMP_ROUND], total: 1 }),
  });
  const { user, address } = await openApp('/procedures', server);
  await chooseAction(user, 'Pump round', 'Copy');
  const dialog = within(await screen.findByRole('dialog', { name: 'Copy Pump round' }));
  await user.type(dialog.getByRole('textbox', { name: /^Code/ }), 'PMP-2');
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(address()).toBe(`/procedures/${NEW_ROUND.id}`));
  expect(server.sent(`POST ${ONE}/copy`)).toEqual([{ code: 'PMP-2', title: 'Pump round (copy)', number: null }]);
});

test('an older version is copied by its number', async () => {
  const server = library({ [`POST ${ONE}/copy`]: () => problem(409, 'procedure.code_taken') });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Copy version 1' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Copy Pump round' }));
  expect(dialog.getByText('From version 1')).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Code/ }), 'PMP-1');
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await expectAlert('This code is already in use.');
  expect(server.sent(`POST ${ONE}/copy`)).toEqual([{ code: 'PMP-1', title: 'Pump round (copy)', number: 1 }]);
});

test('a new procedure is written, and its editor opens', async () => {
  const server = library({
    [`POST ${PROCEDURES}`]: () => Response.json(NEW_ROUND, { status: 201 }),
    ...procedureServer({ item: NEW_ROUND, definition: { sections: [] } }).routes,
  });
  const { user, address } = await openApp('/procedures', server);
  await user.click(await screen.findByRole('button', { name: 'New procedure' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'New procedure' }));
  await user.type(dialog.getByRole('textbox', { name: /^Title/ }), ' Pump round ');
  await user.type(dialog.getByRole('textbox', { name: /^Code/ }), 'PMP-2');
  const sector = dialog.getByRole('combobox', { name: /^Sector/ });
  await user.click(sector);
  await user.click(await listOf(sector).findByRole('option', { name: 'Industry', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(address()).toBe(`/procedures/${NEW_ROUND.id}/edit`));
  expect(server.sent(`POST ${PROCEDURES}`)).toEqual([{
    code: 'PMP-2', title: 'Pump round', description: null, sector: 'Industry', subSector: null, assetCategoryId: null, workTypeId: null,
  }]);
});

test('publishing asks once, says that the version stays, and shows it in the history', async () => {
  const server = library();
  const { user } = await openApp(PAGE, server);
  const publish = await screen.findByRole('button', { name: 'Publish' });
  await waitFor(() => expect(publish).not.toHaveAttribute('aria-disabled'));
  await user.click(publish);
  const question = within(await screen.findByRole('alertdialog', { name: 'Publish Pump round?' }));
  expect(question.getByText(/can no longer be changed/)).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Publish' }));
  expect(await screen.findByText('The new version is published.')).toBeInTheDocument();
  expect(await screen.findByRole('link', { name: 'Version 3' })).toHaveAttribute('href', `${PAGE}/preview?version=3`);
  expect(screen.getByRole('link', { name: 'Version 1' })).toBeInTheDocument();
  expect(server.sent(`POST ${ONE}/publish`)).toEqual([{ version: 7 }]);
});

test('a draft with faults cannot be published, and the page leads to them', async () => {
  await openApp(PAGE, library({ [`GET ${ONE}/draft`]: () => ({ definition: FORM, faults: [{ kind: 'NoText', sectionId: CHECKS }], version: 7 }) }));
  expect(await screen.findByText('The draft has 1 fault and cannot be published yet.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Publish' })).toHaveAttribute('aria-disabled', 'true');
  expect(screen.getByRole('link', { name: 'Show the faults' })).toHaveAttribute('href', `${PAGE}/edit`);
});

test('a person who only plans work reads the versions, without the draft and without any change', async () => {
  const server = library({}, READER);
  await openApp(PAGE, server);
  expect(await screen.findByRole('link', { name: 'Version 2' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Publish' })).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Edit draft' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /^Copy/ })).not.toBeInTheDocument();
  expect(server.asked(`GET ${ONE}/draft`)).toEqual([]);
});

test('the navigation shows procedures and forms only to a person who may read them', async () => {
  const reading = await openApp('/menu', library({}, READER));
  expect((await screen.findAllByRole('link', { name: 'Procedures' })).length).toBeGreaterThan(0);
  expect(screen.getAllByRole('link', { name: 'Forms' }).length).toBeGreaterThan(0);
  reading.unmount();
  await openApp('/menu', new FakeApi({ 'GET /me': account() }));
  await screen.findByRole('heading', { level: 1 });
  expect(screen.queryByRole('link', { name: 'Procedures' })).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Forms' })).not.toBeInTheDocument();
});

test('a person without the right is told so by the server', async () => {
  await openApp('/procedures', library({ [`GET ${PROCEDURES}`]: () => problem(403, 'auth.forbidden') }, account()));
  await expectAlert('You are not allowed to do this.');
});

test('the forms are the published procedures that are in use, and lead to their preview', async () => {
  const server = library();
  await openApp('/forms', server);
  expect(await screen.findByRole('link', { name: 'Pump round' })).toHaveAttribute('href', `${PAGE}/preview?version=2`);
  expect(server.asked(`GET ${PROCEDURES}`)).toEqual(['active=true&published=true&page=1&pageSize=25']);
});
