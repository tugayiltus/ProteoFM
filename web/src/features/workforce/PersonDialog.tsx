import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { VStack } from '@astryxdesign/core/Stack';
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
import { useAllSkills, useRefreshWorkforce, useSendWorkforce, type WorkforcePerson } from './workforce';

/** What a person can do and which kinds of work they take. */
export function PersonDialog({ person, onClose }: { person: WorkforcePerson; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  // What the person saw stays the base, also when the list behind it is read again.
  const [{ id, name, version, skillIds, workTypeIds }] = useState(person);
  const { data: skills, error: skillsError } = useAllSkills();
  const { options: types, error: typesError } = useTypeOptions(workTypeIds);
  const form = useForm({
    initial: { skillIds: joined(skillIds), workTypeIds: joined(workTypeIds) },
    submit: async (values) => {
      const body = { version, skillIds: parted(values.skillIds), workTypeIds: parted(values.workTypeIds) };
      await send(['workforce', orgId, id, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/workforce/{id}', { params: { path: { orgId, id } }, headers, body }))
      ));
      onClose();
    },
  });
  const several = (field: 'skillIds' | 'workTypeIds') => {
    const { value, onChange, htmlName: _name, ...more } = form.field(field);
    return { ...more, value: parted(value), onChange: (next: string[]) => onChange(joined(next)), triggerDisplay: 'labels' as const };
  };
  return (
    <EditDialog
      title={t('workforce.profile')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={skillsError ?? typesError} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <MultiSelector
            {...several('skillIds')}
            label={t('workforce.skills')}
            placeholder={t('workforce.noSkill')}
            options={(skills ?? []).filter((skill) => skill.isActive || skillIds.includes(skill.id)).map((skill) => ({ value: skill.id, label: skill.name }))}
          />
          <MultiSelector
            {...several('workTypeIds')}
            label={t('workTypes.title')}
            description={t('workforce.typesHelp')}
            placeholder={t('workforce.everyType')}
            options={types}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
