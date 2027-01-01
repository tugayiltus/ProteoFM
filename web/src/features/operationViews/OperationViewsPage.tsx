import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { CATALOGUE_ADDRESS, reportAddress, useCatalogue, type ReportItem } from '../reportCatalogue/catalogue';
import { knownView, useOperationViews, viewAddress, type OperationViewItem } from './operationViews';

/** The reports of the catalogue that hold the same numbers. */
function Basis({ reports }: { reports: readonly ReportItem[] }) {
  const { t } = useTranslation();
  return reports.length > 0 && (
    <HStack gap={2} wrap="wrap">
      <Text type="supporting" color="secondary">{`${t('operationViews.basis')}:`}</Text>
      {reports.map(({ id, name, obstacle }) => (
        obstacle ? <Text key={id} type="supporting">{name}</Text> : <Link key={id} href={reportAddress(id)}>{name}</Link>
      ))}
    </HStack>
  );
}

/** A view that cannot be opened stays in the list and says what is missing. */
function ViewEntry({ view: { id, obstacle }, reports }: { view: OperationViewItem; reports: readonly ReportItem[] }) {
  const { t } = useTranslation();
  const known = knownView(id);
  const name = known ? t(`operationViews.name.${known}`) : id;
  return (
    <ListItem
      label={obstacle ? <Text weight="semibold">{name}</Text> : <Link href={viewAddress(id)}>{name}</Link>}
      description={(
        <VStack gap={1}>
          {known && <Text type="supporting" color="secondary">{t(`operationViews.help.${known}`)}</Text>}
          {obstacle && <Text type="supporting">{t(`reportCatalogue.obstacle.${obstacle}`)}</Text>}
          <Basis reports={reports} />
        </VStack>
      )}
      {...(obstacle && { endContent: <Badge variant="neutral" label={t('reportCatalogue.closed')} /> })}
    />
  );
}

/** The operation views: what each one answers and which reports of the catalogue it stands on. */
export default function OperationViewsPage() {
  const { t } = useTranslation();
  const { data: views, error } = useOperationViews();
  const { data: reports, error: reportsError } = useCatalogue();
  return (
    <Page title={t('operationViews.title')} actions={<Button label={t('reportCatalogue.title')} href={CATALOGUE_ADDRESS} />}>
      <ProblemBanner error={error ?? reportsError} />
      <Text>{t('operationViews.intro')}</Text>
      {!views && !error && <Spinner label={t('common.loading')} />}
      {views && (
        <List hasDividers aria-label={t('operationViews.title')}>
          {views.map((view) => <ViewEntry key={view.id} view={view} reports={(reports ?? []).filter(({ id }) => view.reports.includes(id))} />)}
        </List>
      )}
    </Page>
  );
}
