import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { obligationAddress, type ObligationItem } from './environment';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 130;

/** A number that somebody has to look at stands out as soon as it is not zero. */
const Count = ({ value }: { value: number }) => (value > 0 ? <HStack><Badge variant="error" label={value} /></HStack> : <Text>{value}</Text>);

export function ObligationTable({ obligations }: { obligations: readonly ObligationItem[] }) {
  const { t } = useTranslation();
  return (
    <RecordTable<ObligationItem & Record<string, unknown>>
      aria-label={t('environment.title')}
      idKey="id"
      data={[...obligations]}
      columns={[
        {
          key: 'name', header: t('environment.one'), width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ id, name, facilityName }) => (
            <VStack gap={0}>
              <Link href={obligationAddress(id)}>{name}</Link>
              <Text type="supporting" color="secondary">{facilityName}</Text>
            </VStack>
          ),
        },
        {
          key: 'medium', header: t('environment.medium'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ medium }) => t(`environment.mediums.${medium}`),
        },
        {
          key: 'responsible', header: t('workOrders.responsible'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ responsible, team }) => responsible?.name ?? team?.name ?? t('workPage.formerMember'),
        },
        {
          key: 'missing', header: t('environment.missing'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ counts }) => <Count value={counts.missing} />,
        },
        {
          key: 'outside', header: t('environment.outside'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ counts }) => <Count value={counts.outside} />,
        },
      ]}
    />
  );
}
