import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { joined, parted } from './choices';
import { useTypeOptions } from './useTypeOptions';
import { useRefreshWorkforce, useSendWorkforce, type SkillItem } from './workforce';

/** A form holds texts, so this one stands for a chosen box. */
const CHOSEN = 'yes';

/** A skill and the kinds of work that need it. */
export function SkillDialog({ skill, onClose }: { skill: SkillItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  const [start] = useState(skill);
  const { options, error } = useTypeOptions(start?.workTypeIds);
  const form = useForm({
    initial: { name: start?.name ?? '', workTypeIds: joined(start?.workTypeIds ?? []), needsQualification: start?.needsQualification ? CHOSEN : '' },
    required: ['name'],
    submit: async (values) => {
      const content = {
        name: values.name.trim(), workTypeIds: parted(values.workTypeIds), needsQualification: values.needsQualification === CHOSEN,
      };
      await send(['skill', orgId, start?.id, start?.version, content], (headers) => (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/skills/{id}', {
          params: { path: { orgId, id: start.id } }, headers, body: { version: start.version, isActive: start.isActive, ...content },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/skills', { params: { path: { orgId } }, headers, body: content }))));
      onClose();
    },
  });
  const { value, onChange, htmlName: _name, ...types } = form.field('workTypeIds');
  return (
    <EditDialog
      title={t(start ? 'workforce.editSkill' : 'workforce.addSkill')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <MultiSelector
            {...types}
            label={t('workforce.neededFor')}
            description={t('workforce.neededForHelp')}
            placeholder={t('workforce.noType')}
            options={options}
            value={parted(value)}
            onChange={(next) => onChange(joined(next))}
            triggerDisplay="labels"
          />
          <CheckboxInput
            label={t('workforce.needsQualification')}
            description={t('workforce.needsQualificationHelp')}
            value={form.values.needsQualification === CHOSEN}
            onChange={(isChosen) => form.set('needsQualification', isChosen ? CHOSEN : '')}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
