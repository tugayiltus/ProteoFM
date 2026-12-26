import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { MomentInput } from './MomentInput';
import { useMoments } from './useMoments';
import { useRefreshWorkforce, useSendWorkforce, type WorkforcePerson } from './workforce';

const ENDS = ['startsAt', 'endsAt'] as const;

/** When a person is not there. Nobody gets work for that time. */
export function AbsencesDialog({ person: { id, name, absences }, timeZone, onClose }: {
  person: WorkforcePerson; timeZone: string; onClose: () => void;
}) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const orgId = useOrgId();
  const formId = useId();
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  const { watch, read } = useMoments(ENDS, timeZone);
  const form = useForm({
    initial: { startsAt: '', endsAt: '' },
    required: ENDS,
    submit: async (values) => {
      const body = read(values);
      await send(['absence', orgId, id, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/workforce/{id}/absences', { params: { path: { orgId, id } }, headers, body }))
      ));
      form.clear();
    },
  });
  const remove = (absenceId: string) => send(['absence', orgId, id, absenceId], (headers) => (
    unwrap(api.DELETE('/api/v1/orgs/{orgId}/workforce/{id}/absences/{absenceId}', { params: { path: { orgId, id, absenceId } }, headers }))
  ));
  return (
    <EditDialog
      title={t('workforce.absences')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workforce.addAbsence')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      {absences.length === 0 && <Text color="secondary">{t('workforce.noAbsence')}</Text>}
      {absences.length > 0 && (
        <List aria-label={t('workforce.absences')} density="compact" hasDividers>
          {absences.map(({ id: absenceId, startsAt, endsAt }) => {
            const from = dateTimeIn(timeZone, startsAt);
            return (
              <ListItem
                key={absenceId}
                label={t('workforce.fromTo', { from, to: dateTimeIn(timeZone, endsAt) })}
                description={(
                  <ConfirmButton
                    label={t('workforce.removeAbsence', { from })}
                    question={t('workforce.removeAbsenceHelp')}
                    onConfirm={() => remove(absenceId)}
                    isRepeatable
                  />
                )}
              />
            );
          })}
        </List>
      )}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {ENDS.map((end) => (
            <MomentInput key={end} label={t(`workforce.${end}`)} timeZone={timeZone} input={form.field(end)} onEntryErrorChange={watch(end)} />
          ))}
        </VStack>
      </form>
    </EditDialog>
  );
}
