import type { Connection, Kind, Settings } from './connections';

/** The values of the form, which are all texts. */
export interface SettingsValues {
  name: string; secret: string; sessionMinutes: string;
  issuer: string; clientId: string;
  servers: string; security: string; bindDn: string; baseDn: string; loginAttribute: string; subjectAttribute: string;
}
export type SettingsField = keyof SettingsValues;

type Ldap = NonNullable<Settings['ldap']>;

const COMMON: SettingsField[] = ['name'];
const NEEDED: Record<Kind, SettingsField[]> = {
  Oidc: [...COMMON, 'issuer', 'clientId'],
  Ldap: [...COMMON, 'servers', 'bindDn', 'baseDn', 'loginAttribute'],
};

/** The names under which the server reports errors of these fields. */
export const SERVER_NAMES: Partial<Record<SettingsField, string>> = {
  sessionMinutes: 'settings.sessionMinutes',
  issuer: 'settings.oidc.issuer',
  clientId: 'settings.oidc.clientId',
  servers: 'settings.ldap.servers',
  security: 'settings.ldap.security',
  bindDn: 'settings.ldap.bindDn',
  baseDn: 'settings.ldap.baseDn',
  loginAttribute: 'settings.ldap.loginAttribute',
  subjectAttribute: 'settings.ldap.subjectAttribute',
};

const lines = (text: string) => text.split('\n').map((line) => line.trim()).filter((line) => line !== '');

export function toValues(connection?: Connection): Record<SettingsField, string> {
  const { oidc, ldap, sessionMinutes } = connection?.settings ?? {};
  return {
    name: connection?.name ?? '',
    secret: '',
    sessionMinutes: sessionMinutes?.toString() ?? '',
    issuer: oidc?.issuer ?? '',
    clientId: oidc?.clientId ?? '',
    servers: ldap?.servers.join('\n') ?? '',
    security: ldap?.security ?? 'Ldaps',
    bindDn: ldap?.bindDn ?? '',
    baseDn: ldap?.baseDn ?? '',
    loginAttribute: ldap?.loginAttribute ?? 'uid',
    subjectAttribute: ldap?.subjectAttribute ?? 'EntryUuid',
  };
}

export function toSettings(kind: Kind, values: Record<SettingsField, string>): Settings {
  return {
    sessionMinutes: values.sessionMinutes === '' ? null : Number(values.sessionMinutes),
    oidc: kind === 'Oidc' ? { issuer: values.issuer.trim(), clientId: values.clientId.trim() } : null,
    ldap: kind === 'Ldap'
      ? {
        servers: lines(values.servers),
        security: values.security as Ldap['security'],
        bindDn: values.bindDn.trim(),
        baseDn: values.baseDn.trim(),
        loginAttribute: values.loginAttribute.trim(),
        subjectAttribute: values.subjectAttribute as Ldap['subjectAttribute'],
      }
      : null,
  };
}

/** Who receives the secret. The server forgets a stored secret when this changes. */
const target = ({ oidc, ldap }: Settings) =>
  JSON.stringify(ldap ? [ldap.security, ldap.bindDn, ldap.servers] : [oidc?.issuer, oidc?.clientId]);

export const keepsSecret = (values: Record<SettingsField, string>, connection?: Connection) =>
  connection !== undefined && connection.hasSecret && target(connection.settings) === target(toSettings(connection.kind, values));

export const requiredFields = (kind: Kind, values: Record<SettingsField, string>, connection?: Connection): SettingsField[] =>
  keepsSecret(values, connection) ? NEEDED[kind] : [...NEEDED[kind], 'secret'];
