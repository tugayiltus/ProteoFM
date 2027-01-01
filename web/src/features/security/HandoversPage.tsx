import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useLocationTree } from '../locations/locations';
import { SiteFilter } from '../reports/SiteFilter';
import { NewHandoverDialog } from './NewHandoverDialog';
import { handoverAddress, HANDOVER_COLORS, useHandovers, type HandoverItem } from './handovers';
import { INCIDENTS_ADDRESS } from './incidents';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 180;
const CELL_WIDTH = 140;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 160;
const SITE_RIGHTS = ['HandleIncidents'] as const;

/** Who gave a shift to whom, the newest first. */
export default function HandoversPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const navigate = useNavigate();
  const address = useAddressFilter();
  const { data: tree, error: treeError } = useLocationTree();
  const [isGiving, setIsGiving] = useState(false);
  const site = address.id('site');
  const { data, error } = useHandovers({ site, page: address.page });
  const offered = (id: string | null) => {
    setIsGiving(false);
    if (id) {
      void navigate(handoverAddress(id));
    }
  };
  return (
    <Page
      title={t('handovers.title')}
      actions={(
        <>
          {tree && <Button label={t('handovers.new')} variant="primary" onClick={() => setIsGiving(true)} />}
          <Link href={INCIDENTS_ADDRESS}>{t('incidents.title')}</Link>
        </>
      )}
    >
      <ProblemBanner error={treeError} />
      <ListFrame
        address={address}
        filters={<SiteFilter address={address} rights={SITE_RIGHTS} />}
        none={t('handovers.none')}
        error={error}
        data={data}
      >
        <RecordTable<HandoverItem & Record<string, unknown>>
          aria-label={t('handovers.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'shift', header: t('handovers.shift'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, shift, facilityName }) => (
                <VStack gap={0}>
                  <Link href={handoverAddress(id)}>{shift}</Link>
                  <Text type="supporting" color="secondary">{facilityName}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: ({ state }) => <HStack><Badge variant={HANDOVER_COLORS[state]} label={t(`handovers.states.${state}`)} /></HStack>,
            },
            {
              key: 'fromName', header: t('handovers.from'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ fromName }) => <Text>{fromName ?? t('workPage.formerMember')}</Text>,
            },
            {
              key: 'toName', header: t('handovers.to'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ toName }) => <Text>{toName ?? t('workPage.formerMember')}</Text>,
            },
            {
              key: 'incidents', header: t('handovers.incidents'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ incidents }) => <Text>{incidents}</Text>,
            },
            {
              key: 'createdAt', header: t('handovers.givenAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdAt, timeZone }) => <Text>{dateTimeIn(timeZone, createdAt)}</Text>,
            },
          ]}
        />
      </ListFrame>
      {isGiving && tree && <NewHandoverDialog tree={tree} site={site} onOffered={offered} onClose={() => setIsGiving(false)} />}
    </Page>
  );
}
