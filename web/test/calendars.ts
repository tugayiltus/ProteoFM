import type { components } from '../src/api/schema';

type CalendarItem = components['schemas']['CalendarItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const OFFICE_1: CalendarItem = {
  id: id('e1'), seriesId: id('e1'), number: 1, name: 'Office', timeZone: 'Europe/Istanbul',
  hours: [{ day: 'Monday', fromMinute: 480, toMinute: 720 }, { day: 'Monday', fromMinute: 780, toMinute: 1020 }],
  holidays: ['2026-12-25'], publishedAt: '2026-06-01T08:00:00Z', version: 2,
};
export const NIGHT: CalendarItem = {
  id: id('e2'), seriesId: id('e2'), number: 1, name: 'Night shift', timeZone: 'Europe/Istanbul',
  hours: [{ day: 'Sunday', fromMinute: 1320, toMinute: 1440 }], holidays: [], publishedAt: null, version: 3,
};
export const CALENDARS = [OFFICE_1, NIGHT];
