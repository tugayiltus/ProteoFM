import type { components } from '../../api/schema';

export type AccountSecurity = components['schemas']['AccountSecurity'];
export const securityKey = ['profile', 'security'] as const;
