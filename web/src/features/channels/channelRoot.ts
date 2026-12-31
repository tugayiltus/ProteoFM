/** Where the client keeps channels, series and energy. In a file of its own, because meters and measurements need it and channels import those. */
export const channelRoot = (orgId: string) => ['orgs', orgId, 'channels'] as const;
