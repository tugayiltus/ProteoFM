import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDay } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { useOrgId } from '../assets/assets';
import { Upload } from '../files/Upload';
import { DOCUMENT_TYPES, fileBody, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { QualificationNote } from './QualificationNote';
import { useToday } from './schedule';
import { useMoments } from './useMoments';
import { useAllSkills, useQualifications, useRefreshWorkforce, useSendWorkforce, type WorkforcePerson } from './workforce';

/** The proof of a person for their skills. A renewal is a new entry, so that the earlier one stays readable. */
export function QualificationsDialog({ person: { id, name }, timeZone, onClose }: {
  person: Pick<WorkforcePerson, 'id' | 'name'>; timeZone: string; onClose: () => void;
}) {
  const { t } = useTranslation();
  const day = useDay();
  const fileSize = useFileSize();
  const orgId = useOrgId();
  const formId = useId();
  const today = useToday(timeZone);
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  const { data, error } = useQualifications(id);
  const { data: skills, error: skillsError } = useAllSkills();
  const [documentFor, setDocumentFor] = useState<string | null>(null);
  // There is no clock time here. A day that cannot be read still stops the form.
  const { watch, read } = useMoments([], timeZone);
  const form = useForm({
    initial: { skillId: '', validFrom: '', validUntil: '' },
    required: ['skillId', 'validFrom'],
    submit: async ({ skillId, validFrom, validUntil }) => {
      read({});
      const body = { skillId, validFrom, validUntil: validUntil || null };
      await send(['qualification', orgId, id, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/workforce/{id}/qualifications', { params: { path: { orgId, id } }, headers, body }))
      ));
      form.clear();
    },
  });
  const pathOf = (qualificationId: string) => ({ orgId, id, qualificationId });
  const remove = useMutation({
    mutationFn: (qualificationId: string) => send(['qualification', orgId, id, qualificationId], (headers) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/workforce/{id}/qualifications/{qualificationId}', { params: { path: pathOf(qualificationId) }, headers }))
    )),
  });
  const attach = (qualificationId: string, file: File) => (
    send(['qualification-document', orgId, id, qualificationId, file.name, file.type, file.size, file.lastModified], (headers) => {
      const { headers: type, ...body } = fileBody(file);
      return unwrap(api.POST('/api/v1/orgs/{orgId}/workforce/{id}/qualifications/{qualificationId}/document', {
        params: { path: pathOf(qualificationId), query: { name: file.name } }, ...body, headers: { ...type, ...headers },
      }));
    })
  );
  // A removed qualification takes its buttons away.
  const present = useRef<HTMLElement>(null);
  useFocusAfter(remove.isPending, present);
  return (
    <EditDialog
      title={t('workforce.qualifications')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workforce.addQualification')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      {form.isDone && <Done text={t('workforce.qualificationAdded')} />}
      <ProblemBanner error={error ?? skillsError} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      <VStack ref={present} role="group" aria-label={t('workforce.qualifications')} tabIndex={-1}>
        {data?.length === 0 && <Text color="secondary">{t('workforce.noQualification')}</Text>}
        {data && data.length > 0 && (
          <List aria-label={t('workforce.qualifications')} density="compact" hasDividers>
            {data.map((item) => {
              const names = { skill: item.skillName, from: day(item.validFrom) };
              return (
                <ListItem
                  key={item.id}
                  label={item.skillName}
                  description={(
                    <VStack gap={2}>
                      <QualificationNote item={item} today={today} />
                      <HStack gap={2} wrap="wrap">
                        <Button
                          label={t(item.fileId ? 'workforce.replaceDocument' : 'workforce.addDocument', names)}
                          variant="ghost"
                          aria-expanded={documentFor === item.id}
                          onClick={() => setDocumentFor(documentFor === item.id ? null : item.id)}
                        />
                        <ConfirmButton
                          label={t('workforce.removeQualification', names)}
                          question={t('workforce.removeQualificationHelp')}
                          onConfirm={() => remove.mutateAsync(item.id)}
                          isRepeatable
                        />
                      </HStack>
                      {documentFor === item.id && (
                        <Upload
                          label={t('files.choose')}
                          help={t('files.help', { size: fileSize(MAX_FILE_SIZE) })}
                          accept={DOCUMENT_TYPES}
                          send={(file) => attach(item.id, file)}
                          isRepeatable
                        />
                      )}
                    </VStack>
                  )}
                />
              );
            })}
          </List>
        )}
      </VStack>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('skillId')}
            label={t('workforce.skill')}
            placeholder={t('common.choose')}
            options={(skills ?? []).filter(({ isActive }) => isActive).map((skill) => ({ value: skill.id, label: skill.name }))}
            hasSearch
          />
          <DayInput label={t('workforce.validFrom')} input={form.field('validFrom')} onEntryErrorChange={watch('validFrom')} />
          <DayInput
            label={t('workforce.validUntil')}
            description={t('workforce.validUntilHelp')}
            input={form.field('validUntil')}
            onEntryErrorChange={watch('validUntil')}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
