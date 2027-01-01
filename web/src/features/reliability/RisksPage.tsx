import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { ChoiceFilter } from './ChoiceFilter';
import { ConfidenceBadge } from './ConfidenceBadge';
import { RiskTimeline } from './RiskTimeline';
import { CONFIDENCES, RISK_KINDS, RISK_STATES, riskAddress, useRisks, type Risk } from './risks';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 150;
const ASSET_RIGHTS = ['ViewAssets'] as const;

type Row = Risk & Record<string, unknown>;

/** The assets on which something stands out, with the reason and what a person can do. */
export default function RisksPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const address = useAddressFilter();
  const asset = address.id('asset');
  const { data, error } = useRisks({
    site: address.id('site'),
    asset,
    kind: oneOf(RISK_KINDS, address.text('kind')),
    confidence: oneOf(CONFIDENCES, address.text('confidence')),
    state: oneOf(RISK_STATES, address.text('state')),
    page: address.page,
  });
  return (
    <Page title={t('risks.title')}>
      <Text color="secondary">{t('risks.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={ASSET_RIGHTS} />
            <ChoiceFilter address={address} name="kind" label={t('risks.kind')} any={t('risks.anyKind')} all={RISK_KINDS} nameOf={(kind) => t(`risks.kind${kind}`)} />
            <ChoiceFilter
              address={address}
              name="confidence"
              label={t('risks.confidence')}
              any={t('risks.anyConfidence')}
              all={CONFIDENCES}
              nameOf={(confidence) => t(`risks.confidence${confidence}`)}
            />
            <ChoiceFilter address={address} name="state" label={t('locations.state')} any={t('risks.anyState')} all={RISK_STATES} nameOf={(state) => t(`risks.${state}`)} />
            {asset && <Button label={t('maintenance.allAssets')} onClick={() => address.change('asset', null)} />}
          </>
        )}
        none={t('risks.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <VStack gap={6}>
          <VStack gap={3}>
            <Heading level={3} accessibilityLevel={2}>{t('risks.timeline')}</Heading>
            <Text color="secondary">{t('risks.timelineHelp')}</Text>
            <RiskTimeline risks={data?.items ?? []} />
          </VStack>
          <VStack gap={3}>
            <Heading level={3} accessibilityLevel={2}>{t('risks.list')}</Heading>
            <RecordTable<Row>
              aria-label={t('risks.list')}
              data={data?.items ?? []}
              idKey="id"
              columns={[
                {
                  key: 'asset', header: t('assets.asset'), width: proportional(2, { minWidth: NAME_WIDTH }),
                  renderCell: ({ id, asset: item, kind }) => (
                    <VStack gap={0}>
                      <Link href={riskAddress(id)}>{sampleName(t, item)}</Link>
                      <Text type="supporting" color="secondary">{t(`risks.kind${kind}`)}</Text>
                    </VStack>
                  ),
                },
                {
                  key: 'confidence', header: t('risks.confidence'), width: proportional(2, { minWidth: NAME_WIDTH }),
                  renderCell: ({ confidence, reason }) => (
                    <VStack gap={1}>
                      <ConfidenceBadge confidence={confidence} />
                      <Text type="supporting" color="secondary">{t(`risks.reason${reason}`)}</Text>
                    </VStack>
                  ),
                },
                {
                  key: 'horizon', header: t('risks.horizon'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ horizonDays }) => t('risks.nextDays', { count: horizonDays }),
                },
                {
                  key: 'action', header: t('risks.action'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ action }) => t(`risks.action${action}`),
                },
                {
                  key: 'observedAt', header: t('risks.observedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ observedAt }) => dateTime(observedAt),
                },
                {
                  key: 'endedAt', header: t('risks.endedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ endedAt }) => (endedAt ? dateTime(endedAt) : <Badge variant="warning" label={t('risks.open')} />),
                },
              ]}
            />
          </VStack>
        </VStack>
      </ListFrame>
    </Page>
  );
}
