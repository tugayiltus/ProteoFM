// @vitest-environment jsdom
import { screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../test/alerts';
import { FakeApi } from '../../test/fakeApi';
import { openApp } from '../../test/openApp';
import { account } from '../../test/people';
import type { Permission } from '../api/session';
import { isClosedPage } from './closedPages';

const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const TECHNICIAN = may('ViewWorkOrders');

test.each(['/maintenance/plans', '/work-schedule', '/admin/members', '/operations/approvals', '/parts', '/quick-parts', '/vendors', '/purchasing', '/costs', '/security/incidents', '/security/visitors'])('%s opens for nobody whose menu has no entry for it', async (path) => {
  const server = new FakeApi({ 'GET /me': TECHNICIAN });
  await openApp(path, server);
  expect(await screen.findByRole('heading', { level: 1, name: 'This page is not open to you' })).toBeInTheDocument();
  await expectAlert('You are not allowed to do this.');
  expect(within(screen.getByRole('main')).getByRole('link', { name: 'Go to the overview' })).toHaveAttribute('href', '/');
  expect(document.querySelector(`nav a[href="${path}"]`)).toBeNull();
  // The page behind the address never asked the server for its data.
  expect(server.calls.filter(({ route }) => /maintenance|workforce|capacity|members|approvals|parts|vendors|purchas|costs|incidents|visitors/.test(route))).toEqual([]);
});

test('an entry of the menu is open, and a page below it stays with the decision of the server', () => {
  expect(isClosedPage(TECHNICIAN, '/work-orders')).toBe(false);
  expect(isClosedPage(TECHNICIAN, '/work-orders/0199b3a0-0000-7000-8000-00000000e201')).toBe(false);
  // A technician asks for leave there.
  expect(isClosedPage(TECHNICIAN, '/workforce')).toBe(false);
  expect(isClosedPage(may('ViewMembers'), '/admin/members')).toBe(false);
  expect(isClosedPage(TECHNICIAN, '/no-such-page')).toBe(false);
});

test('some pages stay open by a link for those who may read them on the server', () => {
  expect(isClosedPage(TECHNICIAN, '/admin/categories')).toBe(true);
  expect(isClosedPage(may('ViewAssets'), '/admin/categories')).toBe(false);
  expect(isClosedPage(may('ViewLocations'), '/admin/request-catalog')).toBe(false);
  expect(isClosedPage(TECHNICIAN, '/scan')).toBe(true);
  expect(isClosedPage(may('ViewLocations'), '/scan')).toBe(false);
  expect(isClosedPage(may('ViewAssets'), '/inspection-programs')).toBe(true);
  expect(isClosedPage(TECHNICIAN, '/inspection-programs')).toBe(false);
});

test('a form is closed for a person whose lists do not offer it', async () => {
  const server = new FakeApi({ 'GET /me': TECHNICIAN });
  await openApp('/maintenance/plans/new', server);
  expect(await screen.findByRole('heading', { level: 1, name: 'This page is not open to you' })).toBeInTheDocument();
  expect(isClosedPage(may('ManageWorkOrders'), '/maintenance/plans/new')).toBe(false);
  expect(isClosedPage(may('ViewAssets'), '/assets/new')).toBe(true);
  expect(isClosedPage(may('ManageAssets'), '/assets/new')).toBe(false);
  expect(isClosedPage(TECHNICIAN, '/integrations/events')).toBe(true);
  expect(isClosedPage(may('ManageIntegrations'), '/integrations/events')).toBe(false);
});

test('a section is closed together with the entry that leads to it', () => {
  expect(isClosedPage(may('CreateRequests'), '/stock/slow')).toBe(true);
  expect(isClosedPage(may('ViewStock'), '/stock/slow')).toBe(false);
  expect(isClosedPage(may('CreateRequests'), '/assets/critical')).toBe(true);
  expect(isClosedPage(may('ViewAssets'), '/assets/critical')).toBe(false);
  expect(isClosedPage(TECHNICIAN, '/ready-forms')).toBe(true);
  expect(isClosedPage(may('ManageWorkOrders'), '/ready-forms')).toBe(false);
  // Somebody who only receives goods has the orders as an entry of their own.
  expect(isClosedPage(may('ReceiveStock'), '/purchasing/orders')).toBe(false);
  expect(isClosedPage(may('CreateRequests'), '/purchasing/orders')).toBe(true);
});
