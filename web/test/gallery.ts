import type { components } from '../src/api/schema';
import { problem, type Handler, type Reply } from './fakeApi';
import { NORTH } from './people';
import { evaluate, FORM } from './procedures';

type Schemas = components['schemas'];
type GalleryItem = Schemas['GalleryItem'];

export const GALLERY = `/orgs/${NORTH.id}/procedure-gallery`;

const PUMP = { key: 'pump', name: 'Pump' };

export const HEATING_PUMP: GalleryItem = {
  code: 'heating-pump-service', version: 1, sector: 'Housing', subSector: { key: 'apartment_building', name: 'Apartment building' },
  equipmentKind: PUMP, workKind: 'preventive', title: 'Pump service', description: 'For the pump of a heating system.',
};
/** Has the same title as another one. */
export const WASTE_PUMP: GalleryItem = {
  ...HEATING_PUMP, code: 'waste-water-pump-service', sector: 'Industry', subSector: { key: 'waste_water', name: 'Waste water' },
  description: 'For the pump of a waste water pit.',
};
export const LIFT_CHECK: GalleryItem = {
  code: 'lift-visual-check', version: 3, sector: 'Offices', subSector: { key: 'office_building', name: 'Office building' },
  equipmentKind: { key: 'lift', name: 'Lift' }, workKind: 'inspection', title: 'Lift check', description: 'A look at the lift.',
};

const FORMS = [LIFT_CHECK, HEATING_PUMP, WASTE_PUMP];

/** The title in another language than English, so that a test sees which one was asked for. */
export const inLanguage = (form: GalleryItem, language: string): GalleryItem => (language === 'en' ? form : { ...form, title: `${form.title} (${language})` });

/** The ready forms of an installation. `renew` stands for a new version of the application. */
export function galleryServer() {
  const state = { forms: FORMS };
  const listed = (query: URLSearchParams) => {
    const asked = (name: string) => query.get(name);
    const words = (asked('suggestFor') ?? '').toLowerCase().split(' ').filter((word) => word.length > 2);
    return state.forms
      .map((form) => inLanguage(form, asked('language') ?? 'en'))
      .filter((form) => `${form.title} ${form.description} ${form.code}`.toLowerCase().includes((asked('search') ?? '').toLowerCase())
        && [form.sector, null].includes(asked('sector') as GalleryItem['sector'] | null)
        && [form.subSector.key, null].includes(asked('subSector'))
        && [form.equipmentKind.key, null].includes(asked('equipmentKind'))
        && [form.workKind, null].includes(asked('workKind'))
        && (asked('suggestFor') === null || words.some((word) => form.title.toLowerCase().includes(word))));
  };
  const routes: Record<string, Handler | Reply> = {
    [`GET ${GALLERY}`]: (_body, _path, query = new URLSearchParams()) => {
      const items = listed(query);
      const size = Number(query.get('pageSize'));
      return { items: items.slice((Number(query.get('page')) - 1) * size).slice(0, size), total: items.length };
    },
  };
  for (const { code } of FORMS) {
    const current = () => state.forms.find((form) => form.code === code);
    routes[`GET ${GALLERY}/${code}`] = (_body, _path, query = new URLSearchParams()) => {
      const form = current();
      const language = query.get('language') ?? 'en';
      return form ? { form: inLanguage(form, language), language, definition: FORM } : problem(404, 'not_found');
    };
    routes[`POST ${GALLERY}/${code}/preview`] = (body) => evaluate(body as Schemas['ProcedurePreview']);
  }

  return {
    routes,
    /** The version check of the server for a copy. */
    copyInto: (made: Schemas['ProcedureItem'], code: string): Handler => (body) => (
      (body as Schemas['GalleryCopy']).version === state.forms.find((form) => form.code === code)?.version
        ? Response.json(made, { status: 201 })
        : problem(409, 'version.conflict')
    ),
    renew: (code: string) => {
      state.forms = state.forms.map((form) => (form.code === code ? { ...form, version: form.version + 1 } : form));
    },
  };
}
