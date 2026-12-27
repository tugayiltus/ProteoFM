import { Link } from '@astryxdesign/core/Link';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useAmounts } from '../reports/useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 130;
const FIGURE_WIDTH = 100;

interface FiguresRow { id: string; name: string; figures: { count: number; href: string }[] }

/** Figures side by side. Each one is a link to its records, and its name says the row and the column. */
export function FiguresTable({ label, nameHeader, headers, rows }: {
  label: string; nameHeader: string; headers: readonly string[]; rows: readonly FiguresRow[];
}) {
  const { t } = useTranslation();
  const { count: write } = useAmounts();
  return (
    <Table<FiguresRow & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={rows.map((row) => ({ ...row }))}
      columns={[
        { key: 'name', header: nameHeader, width: proportional(2, { minWidth: NAME_WIDTH }), renderCell: ({ name }) => <Text>{name}</Text> },
        ...headers.map((header, position) => ({
          key: `figure${position}`, header, width: proportional(1, { minWidth: FIGURE_WIDTH }),
          renderCell: ({ name, figures }: FiguresRow) => {
            const figure = figures[position];
            return figure && (
              <Link href={figure.href} label={t('dashboard.figure', { name: `${name}, ${header}`, count: write(figure.count) })}>
                {write(figure.count)}
              </Link>
            );
          },
        })),
      ]}
    />
  );
}
