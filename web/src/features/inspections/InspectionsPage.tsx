import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf, placeName } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { ResultBadge } from './ResultBadge';
import {
  canBeginInspections, INSPECTION_STATES, inspectionAddress, NEW_INSPECTION_ADDRESS, STATUS_COLORS, useInspections, type InspectionItem,
} from './inspections';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const MINE = 'mine';

/** The inspections that the person may see, the newest first. */
export default function InspectionsPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const shown = oneOf([MINE], address.text('show'));
  const status = oneOf(INSPECTION_STATES, address.text('status'));
  const site = address.id('site');
  const { data: tree, error: treeError } = useLocationTree();
  const sites = tree?.filter(({ kind }) => kind === 'Facility') ?? [];
  const { data, error } = useInspections({ mine: shown === MINE, state: status, site, page: address.page });
  return (
    <Page
      title={t('inspections.title')}
      actions={canBeginInspections(account) && (
        <Button label={t('inspections.new')} variant="primary" href={inSite(NEW_INSPECTION_ADDRESS, site)} />
      )}
    >
      <ProblemBanner error={treeError} />
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('inspections.show')}
              value={shown}
              placeholder={t('inspections.everything')}
              options={[{ value: MINE, label: t('inspections.mine') }]}
              onChange={(value) => address.change('show', value)}
              hasClear
            />
            <Selector
              label={t('requests.status')}
              value={status}
              placeholder={t('inspections.anyStatus')}
              options={INSPECTION_STATES.map((value) => ({ value, label: t(`inspections.states.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <Selector
              label={t('members.site')}
              value={site}
              placeholder={t('members.anySite')}
              options={sites.map(({ id, name }) => ({ value: id, label: name }))}
              onChange={(value) => address.change('site', value)}
              hasClear
              hasSearch
            />
          </>
        )}
        none={t('inspections.none')}
        error={error}
        data={data}
      >
        <Table<InspectionItem & Record<string, unknown>>
          aria-label={t('inspections.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'procedure', header: t('workProcedure.title'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, procedure, work }) => (
                <VStack gap={0}>
                  <Link href={inspectionAddress(id)}>{procedure.title}</Link>
                  {work && <Text type="supporting" color="secondary">{`${work.number} ${work.title}`}</Text>}
                </VStack>
              ),
            },
            {
              key: 'status', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ status: state, isLate }) => (
                <HStack gap={1} wrap="wrap">
                  <Badge variant={STATUS_COLORS[state]} label={t(`inspections.states.${state}`)} />
                  {isLate && <Badge variant="error" label={t('inspections.states.Late')} />}
                </HStack>
              ),
            },
            {
              key: 'path', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ path, asset }) => (
                <VStack gap={0}>
                  <Text>{placeName(path)}</Text>
                  {asset && <Text type="supporting" color="secondary">{asset.name}</Text>}
                </VStack>
              ),
            },
            {
              key: 'assigneeName', header: t('inspections.filledBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ assigneeName }) => <Text>{assigneeName ?? '–'}</Text>,
            },
            {
              key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ dueAt, timeZone }) => <Text>{dueAt ? dateTimeIn(timeZone, dueAt) : '–'}</Text>,
            },
            {
              key: 'score', header: t('inspections.result'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ status: state, isNonconforming, score }) => (
                state === 'HandedIn' ? <ResultBadge isNonconforming={isNonconforming} score={score} /> : <Text>–</Text>
              ),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
