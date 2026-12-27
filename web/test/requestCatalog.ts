import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { PHOTO } from './files';
import { NORTH } from './people';
import { LEAK } from './requests';
import { WATER } from './workCatalog';

type Schemas = components['schemas'];
type Field = Schemas['ProcedureField'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const START = { phase: 'Start', isRequired: false } as const;
const option = (last: string, label: string) => ({ id: id(last), label });
export const form = (title: string, ...fields: Field[]): Schemas['ProcedureDefinition'] => ({ sections: [{ id: id('fa00'), title, fields }] });

export const SUPPORT: Schemas['CatalogCategory'] = { id: id('f101'), parentId: null, name: 'Technical support', description: null, icon: 'computer' };
export const TRANSPORT: Schemas['CatalogCategory'] = { id: id('f102'), parentId: null, name: 'Transport', description: null, icon: null };

export const POS_SERVICE: Schemas['CatalogService'] = {
  id: id('f201'), number: 1, categoryId: SUPPORT.id, title: 'POS fault', description: 'A card reader does not work.', icon: 'computer',
};
export const RIDE_SERVICE: Schemas['CatalogService'] = {
  id: id('f202'), number: 1, categoryId: TRANSPORT.id, title: 'Vehicle for a trip', description: '', icon: 'transport',
};

export const DEVICE: Field = { ...START, id: id('f301'), type: 'text', label: 'Device number', isRequired: true };
export const NO_POWER = option('f311', 'No power');
export const OTHER_FAULT = option('f312', 'Something else');
export const FAULT_TYPE: Field = { ...START, id: id('f302'), type: 'singleChoice', label: 'Fault type', isRequired: true, options: [NO_POWER, OTHER_FAULT] };
export const FAULT_TEXT: Field = {
  ...START, id: id('f303'), type: 'text', label: 'What happens?', isRequired: true,
  visibleWhen: { type: 'option', fieldId: FAULT_TYPE.id, optionId: OTHER_FAULT.id },
};
export const READER_PHOTO: Field = {
  ...START, id: id('f304'), type: 'photo', label: 'Photo of the reader', contentTypes: ['image/jpeg', 'image/png'], largestBytes: 5_000_000,
};
export const NEEDED_ON: Field = { ...START, id: id('f305'), type: 'date', label: 'Needed on' };
export const SHELF: Field = { ...START, id: id('f306'), type: 'number', label: 'Shelf', unit: '', precision: 0, minimum: 0, maximum: 99 };
export const FOUND_AT: Field = { ...START, id: id('f307'), type: 'place', label: 'Found at' };
export const POS_FORM = form('Device', DEVICE, FAULT_TYPE, FAULT_TEXT, READER_PHOTO);

export const PICKUP: Field = { ...START, id: id('f401'), type: 'text', label: 'Pickup', isRequired: true };
export const DESTINATION: Field = { ...START, id: id('f402'), type: 'text', label: 'Destination', isRequired: true };
export const VAN = option('f411', 'Van');
export const VEHICLE: Field = { ...START, id: id('f403'), type: 'singleChoice', label: 'Vehicle type', isRequired: true, options: [VAN, option('f412', 'Car')] };
export const RIDE_TIME: Field = { ...START, id: id('f404'), type: 'text', label: 'Time', isRequired: true };
export const RIDE_FORM = form('Trip', PICKUP, DESTINATION, VEHICLE, RIDE_TIME);

/** A published version as the portal reads it. */
export const published = (
  { id: service, number, categoryId, title, description }: Schemas['CatalogService'], definition: Schemas['ProcedureDefinition'],
): Schemas['PublishedDefinition'] => ({ id: service, versionId: `${service.slice(0, -4)}a${number}0${service.slice(-1)}`, number, categoryId, title, description, definition });

/** An answer as a request gives it back. */
export const answered = (field: Field, section: string, more: Partial<Schemas['AnsweredField']>): Schemas['AnsweredField'] => ({
  fieldId: field.id, section, label: field.label, unit: null, text: null, number: null, yes: null, options: null, date: null,
  latitude: null, longitude: null, file: null, ...more,
});
/** The form that belongs to a request which was sent with the first version. */
export const SENT_FORM = {
  definitionId: POS_SERVICE.id, number: 1, title: POS_SERVICE.title,
  fields: [answered(DEVICE, 'Device', { text: 'POS-17' }), answered(FAULT_TYPE, 'Device', { options: [NO_POWER.label] })],
};
export const POS_REQUEST: Schemas['PortalRequest'] = {
  ...LEAK, id: id('f501'), number: '2026-00031', title: 'Reader at the counter', categoryName: SUPPORT.name, asset: null, form: SENT_FORM,
};

const portal = `/orgs/${NORTH.id}/request-catalog`;
export const FILES_ROUTE = `POST ${portal}/files`;
export const CATALOG_ROUTE = `GET ${portal}`;
export const formRoute = ({ id: service, number }: Schemas['CatalogService']) => `GET ${portal}/${service}/versions/${number}`;

/** Turns the catalog of the portal on, with the search of the server. */
export function onCatalog(api: FakeApi, services = [POS_SERVICE, RIDE_SERVICE]) {
  return api.on({
    [CATALOG_ROUTE]: () => {
      const search = new URLSearchParams(api.asked(CATALOG_ROUTE).at(-1)).get('search')?.toLowerCase() ?? '';
      const items = services.filter(({ title }) => title.toLowerCase().includes(search));
      return { categories: [SUPPORT, TRANSPORT], services: { items, total: items.length } };
    },
    [formRoute(POS_SERVICE)]: () => published(POS_SERVICE, POS_FORM),
    [formRoute(RIDE_SERVICE)]: () => published(RIDE_SERVICE, RIDE_FORM),
    [FILES_ROUTE]: () => Response.json({ ...PHOTO, id: id('f601') }, { status: 201 }),
  });
}
export const UPLOADED_ID = id('f601');

/** The same service in the administration: version 1 is open, and the draft has the same form. */
export const POS_ITEM: Schemas['RequestDefinitionItem'] = {
  ...POS_SERVICE, categoryId: WATER.id, position: 1, facilityIds: [], departmentIds: [], isActive: true, publishedNumber: 1, version: 4,
};
export const NEW_ITEM: Schemas['RequestDefinitionItem'] = {
  ...RIDE_SERVICE, categoryId: WATER.id, position: 2, facilityIds: [], departmentIds: [], isActive: true, publishedNumber: null, version: 1,
};
export const POS_DRAFT: Schemas['RequestDefinitionDraft'] = { definition: POS_FORM, faults: [], unsupportedFieldIds: [], version: 4 };
export const PLACEMENT: Schemas['CategoryPlacement'] = {
  categoryId: WATER.id, parentId: null, position: 0, description: null, icon: null, isSensitive: false, teamIds: [], version: 1,
};

export const DEFINITIONS = `/orgs/${NORTH.id}/request-definitions`;
export const POS_ROUTE = `${DEFINITIONS}/${POS_ITEM.id}`;
export const PLACEMENT_ROUTE = `/orgs/${NORTH.id}/request-categories/${WATER.id}/placement`;

const state = (field: Field, isVisible = true) => ({
  fieldId: field.id, phase: 'Start', isVisible, isRequired: isVisible && Boolean(field.isRequired), fault: isVisible && field.isRequired ? 'Missing' : null,
  isOutsideExpected: false,
});

/** The answers for the pages of the administration. */
export function onCatalogAdministration(api: FakeApi) {
  return api.on({
    [`GET ${DEFINITIONS}`]: () => ({ items: [POS_ITEM, NEW_ITEM], total: 2 }),
    [`GET ${POS_ROUTE}`]: () => POS_ITEM,
    [`GET ${POS_ROUTE}/draft`]: () => POS_DRAFT,
    [`GET ${POS_ROUTE}/versions`]: () => ({ items: [{ number: 1, title: POS_ITEM.title, description: POS_ITEM.description, publishedAt: '2026-12-20T09:00:00Z' }], total: 1 }),
    [`GET ${POS_ROUTE}/versions/1`]: () => published(POS_SERVICE, POS_FORM),
    [`POST ${POS_ROUTE}/draft/preview`]: () => ({
      isOffered: true,
      evaluation: { fields: [state(DEVICE), state(FAULT_TYPE), state(FAULT_TEXT, false), state(READER_PHOTO)], unknownFieldIds: [] },
    }),
    [`GET ${PLACEMENT_ROUTE}`]: () => PLACEMENT,
  });
}
