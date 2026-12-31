import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { DayInput } from '../assets/DayInput';
import { oneOf, useOrgId } from '../assets/assets';
import { kindsOf, type ConnectorItem, type InboxDifference, type InboxDifferences } from './integrations';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const SHORT_WIDTH = 120;
const WRITTEN = { overflowWrap: 'anywhere' } as const;

type DifferenceRow = InboxDifference & Record<string, unknown>;

function Differences({ result: { compared, differences, isCut } }: { result: InboxDifferences }) {
  const { t } = useTranslation();
  const versionOf = (version: number | null) => (version === null ? t('integrations.compare.noVersion') : String(version));
  return (
    <VStack gap={4}>
      <Text role="status">
        {[t('integrations.compare.compared', { count: compared }), differences.length === 0 && t('integrations.compare.equal')].filter(Boolean).join(' ')}
      </Text>
      {isCut && <Banner status="warning" container="card" title={t('integrations.compare.cut')} />}
      {differences.length > 0 && (
        <Table<DifferenceRow>
          aria-label={t('integrations.compare.list')}
          idKey="key"
          data={differences.map((item) => ({ ...item }))}
          columns={[
            {
              key: 'key',
              header: t('integrations.compare.record'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ key }) => <Text style={WRITTEN}>{key}</Text>,
            },
            {
              key: 'kind',
              header: t('integrations.compare.difference'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ kind, state }) => (
                <VStack gap={0}>
                  <Text>{t(`integrations.compare.kinds.${kind}`)}</Text>
                  {state && <Text type="supporting">{t(`integrations.inboxStates.${state}`)}</Text>}
                </VStack>
              ),
            },
            {
              key: 'theirs',
              header: t('integrations.compare.theirs'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ theirs }) => <Text>{versionOf(theirs)}</Text>,
            },
            {
              key: 'ours',
              header: t('integrations.compare.ours'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ ours }) => <Text>{versionOf(ours)}</Text>,
            },
          ]}
        />
      )}
    </VStack>
  );
}

/** Compares the records of both sides. It only reads, and it asks the outside system each time. */
export function CompareGroup({ connection: { id, scopes } }: { connection: ConnectorItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const kinds = kindsOf(scopes);
  const [kind, setKind] = useState(kinds[0] ?? 'Order');
  const [since, setSince] = useState('');
  const compare = useMutation({
    mutationFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/connectors/{id}/differences', {
      // The day begins at midnight UTC, the same for every person who compares.
      params: { path: { orgId, id }, query: { kind, ...(since && { since: `${since}T00:00:00Z` }) } },
    })),
  });
  return (
    <SettingsGroup title={t('integrations.compare.title')} help={t('integrations.compare.help')}>
      <Selector
        label={t('integrations.compare.kind')}
        options={kinds.map((value) => ({ value, label: t(`integrations.kinds.${value}`) }))}
        value={kind}
        onChange={(value) => {
          setKind(oneOf(kinds, value) ?? kind);
          compare.reset();
        }}
      />
      <DayInput
        label={t('integrations.compare.since')}
        description={t('integrations.compare.sinceHelp')}
        input={{
          value: since,
          onChange: (day) => {
            setSince(day);
            compare.reset();
          },
          isRequired: false,
        }}
      />
      <HStack><Button label={t('integrations.compare.run')} isLoading={compare.isPending} onClick={() => compare.mutate()} /></HStack>
      <ProblemBanner error={compare.error} />
      {compare.data && <Differences result={compare.data} />}
    </SettingsGroup>
  );
}
