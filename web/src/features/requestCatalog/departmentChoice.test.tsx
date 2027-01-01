// @vitest-environment jsdom
import { QueryClientProvider } from '@tanstack/react-query';
import { renderHook, waitFor } from '@testing-library/react';
import { MemoryRouter, Outlet, Route, Routes } from 'react-router';
import { expect, test, vi } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { account, NORTH } from '../../../test/people';
import { ARCHIVE, DEPARTMENTS } from '../../../test/teams';
import { createQueryClient } from '../../api/queries';
import { useAllDepartments as useEveryDepartment } from '../departments/departments';
import { useAllDepartments as useActiveDepartments } from './catalog';

test('a list with the inactive departments does not reach the choice of who sees a service', async () => {
  vi.stubGlobal('fetch', new FakeApi({
    [`GET /orgs/${NORTH.id}/departments`]: (_body, _path, query) => {
      const items = query?.get('active') === 'true' ? DEPARTMENTS.filter(({ isActive }) => isActive) : DEPARTMENTS;
      return { items, total: items.length };
    },
  }).handle);
  const client = createQueryClient();
  const { result } = renderHook(() => ({ every: useEveryDepartment(), active: useActiveDepartments() }), {
    wrapper: ({ children }) => (
      <QueryClientProvider client={client}>
        <MemoryRouter>
          <Routes>
            <Route element={<Outlet context={account()} />}>
              <Route path="*" element={children} />
            </Route>
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>
    ),
  });

  await waitFor(() => {
    expect(result.current.every.data).toContainEqual(ARCHIVE);
    expect(result.current.active.data).toEqual(DEPARTMENTS.filter(({ isActive }) => isActive));
  });
});
