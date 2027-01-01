import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { isAllowedSomewhere } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import type { Address } from './filter';
import { knownView, useOperationViews, type OperationViewItem } from './operationViews';
import { wayTo } from './ways';

/** The views in which somebody can act at once: work by place, repeated faults, late work, the states of the assets and paused work. */
const STEP_IN: readonly string[] = ['V02', 'V03', 'V04', 'V05', 'A13'];

interface Props {
  address: Pick<Address, 'text'>;
  /** The site that the page shows when its address names none. */
  site?: string;
  /** A report leads to the views that stand on it. Without one, these are the views for stepping in. */
  report?: string;
}

/** The ways to the operation views. Each one takes the filter of this page along and knows the way back. */
export function ViewLinks({ address, site, report }: Props) {
  const account = useSignedIn();
  // Who may not see reports has no view to open.
  return isAllowedSomewhere(account, 'ViewReports') && <Links address={address} {...(site && { site })} {...(report && { report })} />;
}

function Links({ address, site, report }: Props) {
  const { t } = useTranslation();
  const { pathname, search } = useLocation();
  // The page works without these ways, and the list of the views says itself why it cannot be read.
  const { data } = useOperationViews();
  const isWanted = ({ id, reports, obstacle }: OperationViewItem) => obstacle === null && (report ? reports.includes(report) : STEP_IN.includes(id));
  const views = data?.filter(isWanted) ?? [];
  const read = (name: string) => address.text(name) ?? (name === 'site' ? site ?? null : null);
  return views.length > 0 && (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t(report ? 'operationViews.standOnReport' : 'operationViews.stepIn')}</Heading>
      <HStack gap={4} wrap="wrap">
        {views.map((view) => {
          const known = knownView(view.id);
          return <Link key={view.id} href={wayTo(view, read, `${pathname}${search}`)}>{known ? t(`operationViews.name.${known}`) : view.id}</Link>;
        })}
      </HStack>
    </VStack>
  );
}
