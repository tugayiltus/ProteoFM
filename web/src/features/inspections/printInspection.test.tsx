// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { FakeApi, problem } from '../../../test/fakeApi';
import { INSPECTIONS, inspectionServer, OPEN } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { saveFile } from '../../shell/saveFile';

vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));

const PDF = `GET ${INSPECTIONS}/${OPEN.id}/pdf`;

test('the print is in the language that was chosen, and a service that is away is named', async () => {
  const api = new FakeApi({
    'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }), ...inspectionServer().routes,
    [PDF]: () => problem(503, 'images.unavailable'),
  });
  const { user } = await openApp(`/inspections/${OPEN.id}`, api);
  const language = await screen.findByRole('combobox', { name: 'Language of the print' });
  await user.click(language);
  await user.click(listOf(language).getByRole('option', { name: 'Deutsch', hidden: true }));
  const button = screen.getByRole('button', { name: 'Download the PDF' });
  await user.click(button);
  await waitFor(() => expect(screen.getAllByRole('alert').some((alert) => alert.textContent !== '')).toBe(true));
  expect(saveFile).not.toHaveBeenCalled();

  api.on({ [PDF]: () => new Response('content', {
    headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': 'attachment; filename=inspection.pdf' },
  }) });
  await user.click(button);
  expect(await screen.findByText('The file inspection.pdf was handed to the browser.')).toBeInTheDocument();
  expect(api.asked(PDF)).toEqual(['language=de', 'language=de']);
  expect(saveFile).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ size: 'content'.length }), 'inspection.pdf');
});
