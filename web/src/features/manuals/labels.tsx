import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { StatusDot, type StatusDotProps } from '@astryxdesign/core/StatusDot';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { FileLink } from '../files/FileLink';
import { todayIn } from '../maintenance/maintenance';
import { manualAddress, manualLabel, stateOfManual, type ManualItem, type ManualState } from './manuals';

const VARIANTS: Record<ManualState, StatusDotProps['variant']> = {
  inForce: 'success', ending: 'warning', upcoming: 'accent', ended: 'neutral', replaced: 'neutral', withdrawn: 'error',
};

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 180;

/** Says in words whether an edition is in force, on the day that the organization has now. */
export function ManualBadge({ manual }: { manual: ManualItem }) {
  const { t } = useTranslation();
  const { organization } = useSignedIn();
  const state = stateOfManual(manual, todayIn(organization.timeZone));
  const name = t(`manuals.state.${state}`);
  return <Text><StatusDot variant={VARIANTS[state]} label={name} /> {name}</Text>;
}

/** Editions of manuals, each with its days and its file. */
export function ManualTable({ label, items }: { label: string; items: ManualItem[] }) {
  const { t } = useTranslation();
  const { day } = useDates();
  return (
    <RecordTable<ManualItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      columns={[
        {
          key: 'title', header: t('manuals.one'), width: proportional(2, { minWidth: TITLE_WIDTH }),
          renderCell: (manual) => (
            <VStack gap={0}>
              <Link href={manualAddress(manual.id)}>{manualLabel(manual)}</Link>
              <Text type="supporting" color="secondary">{`${manual.manufacturer} ${manual.model}`}</Text>
            </VStack>
          ),
        },
        {
          key: 'isInForce', header: t('locations.state'), width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: (manual) => <ManualBadge manual={manual} />,
        },
        {
          key: 'startsOn', header: t('manuals.startsOn'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ startsOn }) => day(startsOn),
        },
        {
          key: 'endsOn', header: t('manuals.endsOn'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ endsOn }) => (endsOn ? day(endsOn) : '–'),
        },
        {
          key: 'file', header: t('files.name'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ file }) => (file ? <FileLink file={file} /> : t('files.none')),
        },
      ]}
    />
  );
}

/** A part of the page with a table. The table gets the whole width. */
export function Section({ title, help, children }: { title: string; help: string; children: ReactNode }) {
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{title}</Heading>
      <Text type="supporting" color="secondary">{help}</Text>
      {children}
    </VStack>
  );
}
