import type { components } from '../src/api/schema';

type State = components['schemas']['OnboardingState'];

export const REGISTRATION_CODE = '3C3C3C3C3C3C3C3C';
export const ATTEMPT = '0199b3a0-0000-7000-8000-0000000000f1';
export const OPENED = { id: '0199b3a0-0000-7000-8000-0000000000f2', slug: 'west-clinic-7k2m', name: 'West Clinic' };
export const INVITED = { id: '0199b3a0-0000-7000-8000-0000000000f3', organization: 'East Hotel', expiresAt: '2027-01-02T08:00:00Z' };

/** A person whose address is confirmed and who has opened nothing yet. */
export const founder = (more: Partial<State> = {}): State => ({
  email: 'gul@mail.test', displayName: 'Gül Kaya', invitations: [], opened: null, ...more,
});

/** The next steps of an organization that has its first rooms. */
export const TOUR: components['schemas']['SetupTour'] = {
  isOpen: true,
  steps: [
    { step: 'Locations', isDone: true }, { step: 'People', isDone: false }, { step: 'Import', isDone: false }, { step: 'Labels', isDone: false },
  ],
};
