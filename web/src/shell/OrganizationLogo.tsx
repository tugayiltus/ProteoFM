interface Props { organizationId: string; logoId: string; size: number; alt?: string }

/** The logo of an organization. Its id stands in the address, so that the browser asks again after a change. */
export function OrganizationLogo({ organizationId, logoId, size, alt = '' }: Props) {
  return (
    <img
      src={`/api/v1/orgs/${organizationId}/settings/logo?v=${logoId}`}
      alt={alt}
      width={size}
      height={size}
      style={{ objectFit: 'contain' }}
    />
  );
}
