import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { FieldStatus } from '@astryxdesign/core/FieldStatus';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { clockTime } from '../../shell/zonedTime';
import { SiteTimeInput } from '../reliability/SiteTimeInput';
import { useSiteTimes } from '../reliability/siteTimes';
import { permitTypeName, useAllPermitTypes, usePermitCrew, usePermitSteps, useSendPermit, type PermitDetails } from './permits';

interface Work { id: string; title: string; timeZone: string }
interface Props {
  work: Work;
  /** The draft that is being changed. It keeps its type. */
  edited?: PermitDetails;
  /** The type that the work needs, when there is only one. */
  typeId?: string;
  onSaved: (id: string | null) => void;
  onClose: () => void;
}

/** Asks for a permit, or changes a draft. The place is the place of the work, so nobody can name another one. */
export function PermitDialog({ work, edited, typeId, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  // The save counts for what the person has read, also when the page behind it is read again.
  const [permit] = useState(edited);
  const types = useAllPermitTypes(!permit);
  const { orgId, send, refresh } = useSendPermit();
  const { update } = usePermitSteps(permit?.item.id ?? '');
  const { timeZone } = work;
  const known = permit && {
    validFrom: { clock: clockTime(permit.item.validFrom, timeZone), instant: permit.item.validFrom },
    validUntil: { clock: clockTime(permit.item.validUntil, timeZone), instant: permit.item.validUntil },
  };
  const times = useSiteTimes<'validFrom' | 'validUntil'>(timeZone, known);
  const form = useForm({
    initial: {
      permitTypeId: permit?.item.type.id ?? typeId ?? '',
      validFrom: known?.validFrom.clock ?? '',
      validUntil: known?.validUntil.clock ?? '',
      crewIds: permit?.crew.map(({ id }) => id).join(' ') ?? '',
      extraMeasures: permit?.extraMeasures ?? '',
    },
    required: ['permitTypeId', 'validFrom', 'validUntil', 'crewIds'],
    submit: async ({ permitTypeId, validFrom, validUntil, crewIds, extraMeasures }) => {
      const period = times.read({ validFrom, validUntil });
      const body = {
        validFrom: period.validFrom ?? '', validUntil: period.validUntil ?? '',
        crewIds: crewIds.split(' ').filter(Boolean), extraMeasures: extraMeasures.trim() || null,
      };
      if (permit) {
        await update({ version: permit.version, ...body });
        onSaved(permit.item.id);
        return;
      }

      const asked = { workOrderId: work.id, permitTypeId, ...body };
      const saved = await send(['new', asked], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits', { params: { path: { orgId } }, headers, body: asked }))
      ));
      onSaved(saved?.item.id ?? null);
    },
  });
  const type = form.values.permitTypeId;
  const [isCrewGone, setIsCrewGone] = useState(false);
  const crew = usePermitCrew(work.id, type);
  const chosen = form.field('crewIds');
  // Somebody who lost a skill or the job stays in the list, so that they can be taken out.
  const gone = (permit?.crew ?? []).filter(({ id }) => crew.data && !crew.data.some((one) => one.id === id));
  const people = [...(crew.data ?? []), ...gone];
  return (
    <EditDialog
      title={t(permit ? 'permits.edit' : 'permits.request')}
      subtitle={work.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={types.error ?? crew.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!permit && (
            <Selector
              {...form.field('permitTypeId')}
              label={t('permits.type')}
              placeholder={t('common.choose')}
              options={(types.data ?? []).filter(({ isActive, publishedNumber }) => isActive && publishedNumber !== null)
                .map((one) => ({ value: one.id, label: permitTypeName(t, one) }))}
              onChange={(value) => {
                setIsCrewGone((isGone) => isGone || chosen.value !== '');
                form.set('permitTypeId', value);
                form.set('crewIds', '');
              }}
            />
          )}
          <SiteTimeInput
            label={t('permits.validFrom')}
            description={t('workOrders.dueHelp', { zone: timeZone })}
            input={form.field('validFrom')}
            onEntry={(isWrong) => times.onEntry('validFrom', isWrong)}
          />
          <SiteTimeInput
            label={t('permits.validUntil')}
            description={t('workOrders.dueHelp', { zone: timeZone })}
            input={form.field('validUntil')}
            onEntry={(isWrong) => times.onEntry('validUntil', isWrong)}
          />
          {type && !crew.data && !crew.error && <Spinner label={t('common.loading')} />}
          {crew.data && people.length === 0 && <EmptyState title={t('permits.noCrew')} headingLevel={2} />}
          {isCrewGone && (
            <FieldStatus type="warning" variant="detached" message={t('permits.crewGone')} />
          )}
          {people.length > 0 && (
            <CheckboxList
              label={t('permits.crew')}
              description={t('permits.crewHelp')}
              value={chosen.value.split(' ').filter(Boolean)}
              onChange={(ids) => {
                setIsCrewGone(false);
                chosen.onChange(ids.join(' '));
              }}
              isRequired
              {...(chosen.status && { status: chosen.status })}
            >
              {people.map(({ id, name, isQualified, isActive }) => (
                <CheckboxListItem
                  key={id}
                  value={id}
                  label={name}
                  {...((!isQualified || !isActive) && { description: <Text type="supporting">{t('permits.unqualified')}</Text> })}
                />
              ))}
            </CheckboxList>
          )}
          <TextArea {...form.field('extraMeasures')} label={t('permits.extraMeasures')} description={t('permits.extraMeasuresHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
