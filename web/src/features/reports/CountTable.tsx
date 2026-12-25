import { Link } from '@astryxdesign/core/Link';
import { ProgressBar } from '@astryxdesign/core/ProgressBar';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 160;
const COUNT_WIDTH = 140;
const FURTHER_WIDTH = 100;

export interface CountRow { id: string; name: string; href?: string; count: number; further?: readonly number[] }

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
          renderCell: ({ further }: CountRow) => <Text>{write(further?.[position] ?? 0)}</Text>,
        })),
      ]}
    />
  );
}
