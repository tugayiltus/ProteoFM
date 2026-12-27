import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Switch } from '@astryxdesign/core/Switch';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { assetEntry, oneOf, useOrgId, type Entry } from '../assets/assets';
import { numberInput, refused, useWrongEntries } from '../maintenance/schedule';
import { RECURRENCE_UNITS } from '../workOrders/repetition';
import { AssetChoice, type Target } from './AssetChoice';
import { InspectorField } from './InspectorField';
import { CONTROL_TYPES, useRefreshChecks, useSendCheck, type ControlPlanItem } from './controls';

const MEMBER = 'Member';
const OUTSIDE = 'Outside';
const FIRST_REMINDER = '14';

type Props = { onClose: () => void } & ({ plan: ControlPlanItem; target?: undefined } | {
  plan?: undefined;
  /** The asset, where it is known already. */
  target?: Target | undefined;
});

/** Writes down a control that comes back, or changes one. */
export function ControlDialog({ plan: shown, target: known, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshChecks();
  const send = useSendCheck();
  // A second try has to be the same request, also when the page behind has been read again.
  const [plan] = useState(shown);
  const [target, setTarget] = useState<Target>(plan ? { site: plan.facilityId, asset: assetEntry(t, plan.asset) } : known ?? { site: '', asset: null });
  const [person, setPerson] = useState<Entry | null>(plan?.inspector ? { id: plan.inspector.id, label: plan.inspector.name } : null);
  const wrong = useWrongEntries();
  const form = useForm({
    initial: {
      assetId: target.asset?.id ?? '', title: plan?.title ?? '', type: plan?.type ?? '', kind: plan?.outsideBody ? OUTSIDE : MEMBER,
      inspectorId: plan?.inspector?.id ?? '', outsideBody: plan?.outsideBody ?? '', standard: plan?.standard ?? '', unit: plan?.unit ?? 'Month',
      every: plan?.every.toString() ?? '', nextDueOn: plan?.nextDueOn ?? '', reminderDays: plan?.reminderDays.toString() ?? FIRST_REMINDER,
      isActive: plan?.state === 'Inactive' ? '' : 'true',
    },
    required: ({ kind }) => [
      'assetId', 'title', 'type', kind === OUTSIDE ? 'outsideBody' : 'inspectorId', 'unit', 'every', 'nextDueOn', 'reminderDays',
    ],
    submit: async (values) => {
      const names = wrong.names();
      if (names.length > 0) {
        throw refused(Object.fromEntries(names.map((name) => [name, ['invalid']])));
      }

      const isOutside = values.kind === OUTSIDE;
      const terms = {
        title: values.title.trim(), type: oneOf(CONTROL_TYPES, values.type) ?? 'Other', inspectorId: isOutside ? null : values.inspectorId,
        outsideBody: isOutside ? values.outsideBody.trim() : null, standard: values.standard.trim() || null,
        unit: oneOf(RECURRENCE_UNITS, values.unit) ?? 'Month', every: Number(values.every), nextDueOn: values.nextDueOn,
        reminderDays: Number(values.reminderDays),
      };
      if (plan) {
        const body = { version: plan.version, isActive: values.isActive === 'true', terms };
        await send([orgId, plan.id, 'control', body], (headers) => (
          unwrap(api.PUT('/api/v1/orgs/{orgId}/controls/{id}', { params: { path: { orgId, id: plan.id } }, body, headers }))
        ));
      } else {
        const body = { assetId: values.assetId, terms };
        await send([orgId, 'control', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/controls', { params: { path: { orgId } }, body, headers }))
        ));
      }

      onClose();
    },
  });
  const { field, set } = form;
  const { watch } = wrong;
  const choosePerson = (next: Entry | null) => {
    setPerson(next);
    set('inspectorId', next?.id ?? '');
  };
  const isOutside = form.values.kind === OUTSIDE;
  return (
    <EditDialog
      title={t(plan ? 'checks.changeControl' : 'checks.newControl')}
      {...((plan ?? known) && target.asset && { subtitle: target.asset.label })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!plan && !known && (
            <AssetChoice
              value={target}
              onChange={(next) => {
                setTarget(next);
                set('assetId', next.asset?.id ?? '');
                if (next.site !== target.site) {
                  choosePerson(null);
                }
              }}
              permission="ManageAssets"
              status={field('assetId').status}
            />
          )}
          <TextInput {...field('title')} label={t('checks.controlTitle')} description={t('checks.controlTitleHelp')} />
          <Selector
            {...field('type')}
            label={t('checks.typeLabel')}
            placeholder={t('common.choose')}
            options={CONTROL_TYPES.map((value) => ({ value, label: t(`checks.type.${value}`) }))}
          />
          <TextInput {...field('standard')} label={t('checks.standard')} description={t('checks.standardHelp')} />
          <Selector
            {...field('kind')}
            label={t('checks.who')}
            options={[{ value: MEMBER, label: t('checks.member') }, { value: OUTSIDE, label: t('checks.outsideBody') }]}
          />
          {isOutside && <TextInput {...field('outsideBody')} label={t('checks.bodyName')} />}
          {!isOutside && target.site && (
            <InspectorField site={target.site} person={person} onChange={choosePerson} status={field('inspectorId').status} />
          )}
          <NumberInput {...numberInput({ field, set, watch, name: 'every' })} label={t('workPage.every')} />
          <Selector
            {...field('unit')}
            label={t('workPage.unit')}
            options={RECURRENCE_UNITS.map((value) => ({ value, label: t(`workPage.unit${value}`) }))}
          />
          <DayInput
            label={t('checks.nextDueOn')}
            description={t('checks.nextDueOnHelp')}
            input={field('nextDueOn')}
            onEntryErrorChange={watch('nextDueOn')}
          />
          <NumberInput
            {...numberInput({ field, set, watch, name: 'reminderDays' })}
            label={t('checks.reminderDays')}
            description={t('checks.reminderDaysHelp')}
          />
          {plan && (
            <Switch
              label={t('checks.isActive')}
              description={t('checks.isActiveHelp')}
              value={form.values.isActive === 'true'}
              onChange={(isActive) => set('isActive', isActive ? 'true' : '')}
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
