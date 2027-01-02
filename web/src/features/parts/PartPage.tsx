import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf, useOrgId } from '../assets/assets';
import { FileList } from '../files/FileList';
import { fileBody } from '../files/files';
import { FigureCard } from '../reports/FigureCard';
import { MovementList } from './MovementList';
import { PartLinks } from './PartLinks';
import { PartPhoto } from './PartName';
import { PartSupplyTab } from './PartSupplyTab';
import { SerialList } from './SerialList';
import { EntryDialog } from './StockDialogs';
import { StockList } from './StockList';
import { editPartAddress, freeOf, isLow, partEntry, usePart, usePartFiles, useRefreshStock, type PartDetails } from './parts';
import { useAmounts } from './useAmounts';

const TABS = ['details', 'supply', 'stock', 'movements', 'serials', 'files'] as const;
const PHOTO = 160;
/** The narrowest figure, in pixels. */
const FIGURE_WIDTH = 130;
const FIGURES_IN_A_ROW = 4;

function Details({ details, canManage }: { details: PartDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { amount, cost } = useAmounts();
  const { part } = details;
  const level = (value: number | null) => (value === null ? '–' : amount(value, part.unit));
  const unitCost = cost(part);
  return (
    <DetailColumns
      facts={(
        <>
          <PartPhoto photoId={part.photoId} size={PHOTO} />
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('parts.sku')}>{part.sku}</MetadataListItem>
            <MetadataListItem label={t('parts.category')}>{part.category ?? '–'}</MetadataListItem>
            <MetadataListItem label={t('parts.barcode')}>{part.barcode ?? '–'}</MetadataListItem>
            <MetadataListItem label={t('parts.supplier')}>{part.supplierName ?? '–'}</MetadataListItem>
            <MetadataListItem label={t('parts.supplierCode')}>{part.supplierCode ?? '–'}</MetadataListItem>
            <MetadataListItem label={t('parts.leadTime')}>
              {part.leadTimeDays === null ? '–' : t('parts.leadDays', { count: part.leadTimeDays })}
            </MetadataListItem>
            {unitCost !== null && <MetadataListItem label={t('parts.unitCost')}>{unitCost}</MetadataListItem>}
          </MetadataList>
        </>
      )}
    >
      <SettingsGroup title={t('parts.tabs.stock')}>
        <Grid columns={{ minWidth: FIGURE_WIDTH, max: FIGURES_IN_A_ROW }} gap={3}>
          <FigureCard name={t('stock.onHand')} value={amount(part.onHand, part.unit)} />
          <FigureCard name={t('stock.reserved')} value={amount(part.reserved, part.unit)} />
          <FigureCard name={t('stock.available')} value={amount(freeOf(part), part.unit)} {...(isLow(part) && { note: t('parts.low') })} />
          <FigureCard name={t('parts.reorderPoint')} value={level(part.reorderPoint)} />
        </Grid>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('parts.minimumStock')}>{level(part.minimumStock)}</MetadataListItem>
          <MetadataListItem label={t('parts.maximumStock')}>{level(part.maximumStock)}</MetadataListItem>
        </MetadataList>
      </SettingsGroup>
      <SettingsGroup title={t('parts.properties')}>
        {part.properties.length === 0 && <Text color="secondary">{t('parts.noProperties')}</Text>}
        {part.properties.length > 0 && (
          <MetadataList label={HALF_FOR_LABELS}>
            {part.properties.map(({ name, value }) => <MetadataListItem key={name} label={name}>{value}</MetadataListItem>)}
          </MetadataList>
        )}
      </SettingsGroup>
      <PartLinks details={details} canManage={canManage} />
    </DetailColumns>
  );
}

/** The photo and the documents of a part. The first photo stands beside the part in the lists. */
function PartFiles({ id, canManage }: { id: string; canManage: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { data, error } = usePartFiles(id, useAddressFilter().page);
  const send = (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/parts/{id}/files', {
    params: { path: { orgId, id }, query: { name: file.name } }, ...fileBody(file),
  }));
  return <FileList label={t('assets.files')} data={data} error={error} canManage={canManage} send={send} refresh={useRefreshStock()} />;
}

/** One part: what it is, where it lies, how it moved, and its files. */
export default function PartPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { id = '' } = useParams();
  const address = useAddressFilter();
  const panelId = useId();
  const { data, error } = usePart(id);
  const [isReceiving, setIsReceiving] = useState(false);
  const canManage = isAllowed(account, 'ManageParts');
  const tab = oneOf(TABS, address.text('tab')) ?? 'details';
  return (
    <Page
      title={data?.part.name ?? t('parts.part')}
      actions={data && (
        <HStack gap={2} wrap="wrap">
          {data.part.isActive && isAllowedSomewhere(account, 'ReceiveStock') && (
            <Button label={t('stock.receive')} variant="primary" onClick={() => setIsReceiving(true)} />
          )}
          {canManage && <Button label={t('departments.edit')} href={editPartAddress(id)} />}
        </HStack>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Text color="secondary">{data.part.sku}</Text>
            {!data.part.isActive && <Badge label={t('assets.inactive')} />}
          </HStack>
          <TabList
            role="tablist"
            aria-label={t('parts.sections')}
            value={tab}
            onChange={(value) => address.changeAll({ tab: value, kind: null, serials: null, search: null, store: null, quantity: null })}
            hasDivider
          >
            {TABS.map((value) => <Tab key={value} value={value} label={t(`parts.tabs.${value}`)} panelId={panelId} />)}
          </TabList>
          <VStack id={panelId} role="tabpanel" aria-label={t(`parts.tabs.${tab}`)}>
            {tab === 'details' && <Details details={data} canManage={canManage} />}
            {tab === 'supply' && <PartSupplyTab part={data.part} />}
            {tab === 'stock' && <StockList about="part" id={id} />}
            {tab === 'movements' && <MovementList about="part" id={id} />}
            {tab === 'serials' && <SerialList partId={id} />}
            {tab === 'files' && <PartFiles id={id} canManage={canManage} />}
          </VStack>
          {isReceiving && <EntryDialog what="receive" part={partEntry(data.part)} onClose={() => setIsReceiving(false)} />}
        </>
      )}
    </Page>
  );
}
