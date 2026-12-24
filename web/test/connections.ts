import type { components } from '../src/api/schema';

export type ProviderView = components['schemas']['ProviderView'];

export const OIDC: ProviderView = {
  id: '0199b3a0-0000-7000-8000-0000000000c1', kind: 'Oidc', name: 'North Entra',
  settings: { sessionMinutes: null, oidc: { issuer: 'https://login.north.test', clientId: 'proteofm' }, ldap: null },
  hasSecret: true, isEnabled: false, isTested: true, revision: 4, lastSuccessAt: null, domains: [],
};
export const LDAP: ProviderView = {
  id: '0199b3a0-0000-7000-8000-0000000000c2', kind: 'Ldap', name: 'North directory',
  settings: {
    sessionMinutes: 120, oidc: null,
    ldap: {
      servers: ['ldap1.north.test:636', 'ldap2.north.test:636'], security: 'Ldaps', bindDn: 'cn=reader', baseDn: 'ou=people',
      loginAttribute: 'uid', subjectAttribute: 'EntryUuid',
    },
  },
  hasSecret: true, isEnabled: true, isTested: true, revision: 2, lastSuccessAt: '2026-12-24T09:30:00Z',
  domains: [{ domain: 'north.test', isDefault: true, isVerified: true }],
};
