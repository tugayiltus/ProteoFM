// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { HOT_WORK, HOT_WORK_PAGE, onPermits, PERMIT_TYPES, ROOF_WORK } from '../../../test/permits';
import { rowOf } from '../../../test/queries';
import { CLEANING, INSPECTION, REQUEST_CATEGORIES, WATER, WORK_TYPES } from '../../../test/workCatalog';
import { ELECTRICAL, SKILLS } from '../../../test/workforce';

const ONE = `${PERMIT_TYPES}/${HOT_WORK.id}`;
const PAGE = `/admin/work-permit-types/${HOT_WORK.id}`;
const server = (more: Record<string, Handler | Reply> = {}) => onPermits(new FakeApi({
  'GET /me': account({ permissions: (['ManageCategories', 'ViewWorkOrders', 'ManageWorkOrders'] as const).map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${SKILLS}`]: () => ({ items: [ELECTRICAL], total: 1 }),
  [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
}), more);
const dialogOf = async () => within(await screen.findByRole('dialog'));

test('the list shows which version counts, and a new type leads to its page', async () => {
  const api = server({
    [`POST ${PERMIT_TYPES}`]: () => ({ ...HOT_WORK_PAGE, item: ROOF_WORK }),
    [`GET ${PERMIT_TYPES}/${ROOF_WORK.id}`]: () => ({ item: ROOF_WORK, draft: { ...HOT_WORK_PAGE.draft, risks: [] }, published: null, requirements: [] }),
    [`GET ${PERMIT_TYPES}/${ROOF_WORK.id}/versions`]: () => ({ items: [], total: 0 }),
  });
  const { user, address } = await openApp('/admin/work-permit-types', api);
  expect((await rowOf('Hot work')).getByText('2')).toBeInTheDocument();
  expect((await rowOf('Work on the roof')).getByText('Not published yet')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Add a type' }));
  const dialog = await dialogOf();
  await user.type(dialog.getByRole('textbox', { name: /^Name of the type/ }), ' Work on the roof ');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(address()).toBe(`/admin/work-permit-types/${ROOF_WORK.id}`));
  expect(api.sent(`POST ${PERMIT_TYPES}`)).toEqual([{ name: 'Work on the roof' }]);
  expect(await screen.findByText('No kind of work and no category needs it.')).toBeInTheDocument();
});

test('a type shows the next version, the work that needs it and its versions', async () => {
  await openApp(PAGE, server());
  expect(await screen.findByRole('heading', { level: 1, name: 'Hot work' })).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'Risks' })).getByText('Sparks can set insulation on fire.')).toBeInTheDocument();
  expect(await screen.findByText(`Documents of the crew: ${ELECTRICAL.name}`)).toBeInTheDocument();
  expect(screen.getByText('Lasts 8 hours at most.')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'Work that needs this permit' })).getByText(WATER.name)).toBeInTheDocument();
  expect(await screen.findByText('Version 2')).toBeInTheDocument();
});

test('one line is one point of the next version', async () => {
  const api = server({ [`PUT ${ONE}/draft`]: () => HOT_WORK_PAGE });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Write the next version' }));
  const dialog = await dialogOf();
  const risks = dialog.getByRole('textbox', { name: /^Risks/ });
  await user.clear(risks);
  await user.type(risks, 'Fire{Enter}{Enter} Smoke {Enter}Fire');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(`PUT ${ONE}/draft`)).toEqual([{ version: 4, terms: { ...HOT_WORK_PAGE.draft, risks: ['Fire', 'Smoke'] } }]));
});

test('a longest time that cannot be read is not saved', async () => {
  const api = server({ [`PUT ${ONE}/draft`]: () => HOT_WORK_PAGE });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Write the next version' }));
  const dialog = await dialogOf();
  const hours = dialog.getByRole('spinbutton', { name: /^Longest time/ });
  await user.clear(hours);
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(api.sent(`PUT ${ONE}/draft`)).toEqual([]);
});

test('publishing asks first', async () => {
  const api = server({ [`POST ${ONE}/publish`]: () => ({ ...HOT_WORK_PAGE, published: HOT_WORK_PAGE.draft }) });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Publish' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(question.getByText(/^New permits get this version\./)).toBeInTheDocument();
  expect(api.sent(`POST ${ONE}/publish`)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Publish' }));
  await waitFor(() => expect(api.sent(`POST ${ONE}/publish`)).toEqual([{ version: 4 }]));
});

test('after publishing the button is gone, and the focus goes to the title', async () => {
  let type = HOT_WORK_PAGE;
  const { user } = await openApp(PAGE, server({
    [`GET ${ONE}`]: () => type,
    [`POST ${ONE}/publish`]: () => {
      type = { ...HOT_WORK_PAGE, published: HOT_WORK_PAGE.draft };
      return type;
    },
  }));
  await user.click(await screen.findByRole('button', { name: 'Publish' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish' }));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Publish' })).not.toBeInTheDocument());
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('the kinds of work and the categories that need the permit are chosen', async () => {
  const api = server({ [`PUT ${ONE}/requirements`]: () => HOT_WORK_PAGE });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Choose the work' }));
  const dialog = await dialogOf();
  await user.click(await dialog.findByRole('checkbox', { name: CLEANING.name ?? '' }));
  await user.click(await dialog.findByRole('checkbox', { name: WATER.name }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(`PUT ${ONE}/requirements`)).toEqual([{ version: 4, workTypeIds: [INSPECTION.id, CLEANING.id], categoryIds: [] }]));
});

test('a given type keeps its name', async () => {
  const api = server({ [`PUT ${ONE}`]: () => HOT_WORK_PAGE });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Edit' }));
  const dialog = await dialogOf();
  expect(dialog.queryByRole('textbox', { name: /^Name of the type/ })).not.toBeInTheDocument();
  await user.click(dialog.getByRole('checkbox', { name: /^In use/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(`PUT ${ONE}`)).toEqual([{ version: 4, name: null, isActive: false }]));
});
