import { Badge } from '@astryxdesign/core/Badge';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFilters } from '../../shell/ListFilters';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { ownPagesFor, REPORT_GROUPS, reportAddress, useCatalogue, type ReportItem } from './catalogue';

function Group({ title, children }: { title: string; children: ReactNode }) {
  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{title}</Heading>
      <List hasDividers aria-label={title}>{children}</List>
    </VStack>
  );
}

/** A report that cannot be opened says why, so that nobody looks for it in vain. */
function ReportEntry({ report }: { report: ReportItem }) {
  const { t } = useTranslation();
  const { id, name, description, obstacle } = report;
  const text = obstacle ? `${description} ${t(`reportCatalogue.obstacle.${obstacle}`)}` : description;
  return (
    <ListItem
      label={obstacle ? <Text weight="semibold">{name}</Text> : <Link href={reportAddress(id)}>{name}</Link>}
      description={<Text type="supporting">{text}</Text>}
      {...(obstacle && { endContent: <Badge variant="neutral" label={t('reportCatalogue.closed')} /> })}
    />
  );
}

/** Every report in its group. The search looks at names and descriptions. */
export default function CataloguePage() {
  const { t, i18n } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data: reports, error } = useCatalogue();
  const lower = (text: string) => text.toLocaleLowerCase(i18n.language);
  const wanted = lower(address.search.trim());
  const isWanted = (...texts: string[]) => texts.some((text) => lower(text).includes(wanted));
  const found = reports?.filter(({ name, description }) => isWanted(name, description)) ?? [];
  const ownPages = ownPagesFor(account)
    .map(({ href, text, title }) => ({ href, name: t(title), description: t(`reportCatalogue.ownPageHelp.${text}`) }))
    .filter(({ name, description }) => isWanted(name, description));
  return (
    <Page title={t('reportCatalogue.title')}>
      <ProblemBanner error={error} />
      <ListFilters address={address} searchLabel={t('reportCatalogue.search')} />
      {!reports && !error && <Spinner label={t('common.loading')} />}
      {reports && found.length === 0 && ownPages.length === 0 && <EmptyState title={t('reportCatalogue.none')} headingLevel={2} />}
      {REPORT_GROUPS.map((group) => {
        const items = found.filter((report) => report.group === group);
        return items.length > 0 && (
          <Group key={group} title={t(`reportCatalogue.group.${group}`)}>
            {items.map((report) => <ReportEntry key={report.id} report={report} />)}
          </Group>
        );
      })}
      {(reports ?? error) && ownPages.length > 0 && (
        <Group title={t('reportCatalogue.ownPages')}>
          {ownPages.map(({ href, name, description }) => (
            <ListItem key={href} label={<Link href={href}>{name}</Link>} description={<Text type="supporting">{description}</Text>} />
          ))}
        </Group>
      )}
    </Page>
  );
}
