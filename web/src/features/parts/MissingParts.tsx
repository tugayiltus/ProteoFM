import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useWorkMaterials } from './materials';
import { partLabel } from './parts';
import { useAmounts } from './useAmounts';

function Missing({ workOrderId }: { workOrderId: string }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { data, error } = useWorkMaterials(workOrderId);
  if (data?.isEnough === null) {
    return <Text color="secondary">{t('workMaterials.hiddenStock')}</Text>;
  }

  const missing = (data?.parts ?? []).flatMap((part) => (part.missing ? [{ ...part, missing: part.missing }] : []));
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {missing.length > 0 && (
        <List hasDividers header={t('workMaterials.stopsStart')} aria-label={t('workMaterials.stopsStart')}>
          {missing.map((part) => (
            <ListItem key={part.partId} label={partLabel(part)} description={<Text type="supporting">{amount(part.missing, part.unit)}</Text>} />
          ))}
        </List>
      )}
    </>
  );
}

/** Says beside the refusal of a start which parts are missing. The refusal itself names none. */
export function MissingParts({ workOrderId, error }: { workOrderId: string; error: unknown }) {
  return error instanceof ApiError && error.code === 'work_order.parts_missing' ? <Missing workOrderId={workOrderId} /> : null;
}
