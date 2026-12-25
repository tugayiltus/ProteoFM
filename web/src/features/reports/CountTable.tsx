import { Link } from '@astryxdesign/core/Link';
import { ProgressBar } from '@astryxdesign/core/ProgressBar';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 160;
const COUNT_WIDTH = 140;
const FURTHER_WIDTH = 100;

/** A number beside the count, with the address of the records behind it. */
interface FurtherCount { count: number; href?: string }

export interface CountRow { id: string; name: string; href?: string; count: number; further?: readonly FurtherCount[] }

interface Props {
  /** What the table is about, for a screen reader. */
  label: string;
  nameHeader: string;
  countHeader: string;
  /** The headers of the further numbers of each row. */
  furtherHeaders?: readonly string[];
  rows: readonly CountRow[];
}

/** Bars that compare counts. Each bar stands under its number, so the table says the same without the picture. */
export function CountTable({ label, nameHeader, countHeader, furtherHeaders, rows }: Props) {
  const { t } = useTranslation();
  const { count: write } = useAmounts();
  const largest = Math.max(1, ...rows.map(({ count }) => count));
  return (
    <Table<CountRow & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={rows.map((row) => ({ ...row }))}
      columns={[
        {
          key: 'name', header: nameHeader, width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ name, href }) => (href ? <Link href={href}>{name}</Link> : <Text>{name}</Text>),
        },
        {
          key: 'count', header: countHeader, width: proportional(2, { minWidth: COUNT_WIDTH }),
          renderCell: ({ name, count }) => (
            <VStack gap={1}>
              <Text>{write(count)}</Text>
              <VStack aria-hidden="true"><ProgressBar label={name} isLabelHidden value={count} max={largest} /></VStack>
            </VStack>
          ),
        },
        ...(furtherHeaders ?? []).map((header, position) => ({
          key: `further${position}`, header, width: proportional(1, { minWidth: FURTHER_WIDTH }),
          renderCell: ({ name, further }: CountRow) => {
            const { count, href }: FurtherCount = further?.[position] ?? { count: 0 };
            return href
              ? <Link href={href} label={t('dashboard.figure', { name: `${name}, ${header}`, count: write(count) })}>{write(count)}</Link>
              : <Text>{write(count)}</Text>;
          },
        })),
      ]}
    />
  );
}
