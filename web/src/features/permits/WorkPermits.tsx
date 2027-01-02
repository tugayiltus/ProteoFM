import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState, type Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { PermitDialog } from './PermitDialog';
import { PermitTable } from './PermitTable';
import { WorkNeedsDialog } from './WorkNeedsDialog';
import { permitAddress, permitTypeName, useWorkOrderPermits } from './permits';

/** Which permits the work needs, what is missing before it may begin, which needs somebody lifted, and the permits it has. */
export function WorkPermits({ workOrder, headingRef }: {
  workOrder: WorkOrderDetails;
  /** Gets the focus from the notice at the top of the page. */
  headingRef?: Ref<HTMLHeadingElement>;
}) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const navigate = useNavigate();
  const { data, error } = useWorkOrderPermits(workOrder.id);
  const [open, setOpen] = useState<'request' | 'needs' | null>(null);
  const [hasSaved, setHasSaved] = useState(false);
  useFocusAfter(open !== null);
  const close = () => setOpen(null);
  const saved = () => {
    setHasSaved(true);
    close();
  };
  const changeNeeds = () => {
    setHasSaved(false);
    setOpen('needs');
  };
  if (!data) {
    return error ? <SettingsGroup title={t('permits.title')}><ProblemBanner error={error} /></SettingsGroup> : null;
  }

  const { needs, lifted, permits, canRequest, canRequire } = data;
  if (needs.length + lifted.length + permits.length === 0 && !canRequire && !open) {
    return null;
  }

  const missing = needs.filter(({ gap }) => gap === 'Missing');
  const only = missing.length === 1 ? missing[0]?.type.id : undefined;
  return (
    <SettingsGroup title={t('permits.title')} help={t('permits.workHelp')} {...(headingRef && { headingRef })}>
      <ProblemBanner error={error} />
      {hasSaved && !open && <Done text={t('common.saved')} />}
      {needs.length === 0 && <Text color="secondary">{t('permits.noNeeds')}</Text>}
      {needs.length > 0 && (
        <List aria-label={t('permits.needs')} hasDividers>
          {needs.map(({ type, gap }) => (
            <ListItem
              key={type.id}
              label={permitTypeName(t, type)}
              description={(
                <VStack gap={1}>
                  <HStack><Badge variant={gap ? 'warning' : 'success'} label={t(gap ? 'permits.mayNotStart' : 'permits.mayStart')} /></HStack>
                  {gap && <Text>{t(`permits.gaps.${gap}`)}</Text>}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {lifted.length > 0 && (
        <List aria-label={t('permits.lifted')} header={t('permits.lifted')} hasDividers>
          {lifted.map(({ type, liftedByName, liftedAt, reason }) => (
            <ListItem
              key={`${type.id} ${liftedAt}`}
              label={permitTypeName(t, type)}
              description={(
                <VStack gap={0}>
                  <Text type="supporting">{`${liftedByName ?? t('workPage.formerMember')}, ${dateTimeIn(workOrder.timeZone, liftedAt)}`}</Text>
                  <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{reason}</Text>
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {permits.length > 0 && <PermitTable label={t('permits.title')} permits={permits} isOfOneWork />}
      <HStack gap={2} wrap="wrap">
        {canRequest && <Button label={t('permits.request')} onClick={() => setOpen('request')} />}
        {canRequire && <Button label={t('permits.changeNeeds')} onClick={changeNeeds} />}
      </HStack>
      {open === 'request' && (
        <PermitDialog
          work={workOrder}
          {...(only && { typeId: only })}
          onSaved={(id) => {
            close();
            if (id) {
              void navigate(permitAddress(id));
            }
          }}
          onClose={close}
        />
      )}
      {open === 'needs' && <WorkNeedsDialog workOrder={workOrder} permits={data} onSaved={saved} onClose={close} />}
    </SettingsGroup>
  );
}
