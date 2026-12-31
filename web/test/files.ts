import { File as NodeFile } from 'node:buffer';
import type { components } from '../src/api/schema';

type FileItem = components['schemas']['FileItem'];

const id = (end: string) => `0199b3a0-0000-7000-8000-0000000f00${end}`;

export const PHOTO: FileItem = {
  id: id('01'), name: 'pump.jpg', contentType: 'image/jpeg', size: 2_400_000, hasThumbnail: true,
  scanState: 'Clean', createdByName: 'Ada Yılmaz', createdAt: '2026-12-24T09:00:00Z',
};
export const MANUAL: FileItem = {
  id: id('02'), name: 'manual.pdf', contentType: 'application/pdf', size: 81_000, hasThumbnail: false,
  scanState: 'Clean', createdByName: null, createdAt: '2026-12-20T09:00:00Z',
};
export const CLIP: FileItem = {
  id: id('03'), name: 'bleeding.mp4', contentType: 'video/mp4', size: 12, hasThumbnail: false,
  scanState: 'Clean', createdByName: 'Ada Yılmaz', createdAt: '2026-12-22T09:00:00Z',
};
export const FILES = [PHOTO, MANUAL];

export const SETTINGS: components['schemas']['OrganizationSettings'] = {
  name: 'North Campus', slug: 'north', defaultLocale: 'en', timeZone: 'Europe/Istanbul', logoId: null, logoState: null, personalDataNote: null, version: 3, repeatDays: 30,
};

export const STEPS: components['schemas']['SetupStepItem'][] = [
  { step: 'Logo', isDone: false }, { step: 'Locations', isDone: true }, { step: 'Members', isDone: false },
  { step: 'Categories', isDone: true }, { step: 'Assets', isDone: true },
];

/** A file to choose. It is the one of Node, because Vitest cannot send the one of jsdom as a request body. */
export const chosenFile = (name: string, type: string): File => new NodeFile(['pixels'], name, { type }) as unknown as File;
