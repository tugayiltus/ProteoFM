import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDebounced } from '../../shell/useDebounced';
import { oneOf, useOrgId } from '../assets/assets';
import { fullName } from '../departments/departments';
import { useLocationTree } from '../locations/locations';
import { FormFields } from './FormFields';
import { faultOf, hasContent, toRequestAnswer, type Answers } from './answers';
import { draftAddress, serviceAddress, useAllDepartments, useDraft, useService, type ServiceDraft, type ServiceItem } from './catalog';
import { allFields, type FormDefinition } from './form';

const ROLES = ['Requester', 'Technician', 'SecurityGuard', 'StoreKeeper', 'Purchaser', 'Planner', 'FacilityAdmin', 'OrgAdmin'] as const;
type Role = (typeof ROLES)[number];
/** The width of a common phone, in pixels. */
const PHONE_WIDTH = 390;
/** The server looks only whether a file is there. Nothing is sent to it from the preview. */
const ANY_FILE = '00000000-0000-4000-8000-000000000000';

/** The answers that say something, as the server takes them. Those with a fault are named here at once. */
function sendable(definition: FormDefinition, answers: Answers) {
  return allFields(definition).flatMap((field) => {
    const answer = answers[field.id];
    return answer && hasContent(answer) && faultOf(field, answer) === null ? [toRequestAnswer(field.id, answer, answer.file && ANY_FILE)] : [];
  });
}

function TryOut({ service, draft: { definition, version } }: { service: ServiceItem; draft: ServiceDraft }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { data: tree, error: treeError } = useLocationTree();
  const { data: departments, error: departmentsError } = useAllDepartments();
  const [facility, setFacility] = useState<string | null>(null);
  const [role, setRole] = useState<Role>('Requester');
  const [departmentId, setDepartmentId] = useState<string | null>(null);
  const [answers, setAnswers] = useState<Answers>({});
  const [isChecked, setIsChecked] = useState(false);
  const facilities = (tree ?? []).filter(({ kind }) => kind === 'Facility');
  const facilityId = facility ?? facilities[0]?.id;
  const sent = useDebounced(JSON.stringify(sendable(definition, answers)));
  const { data, error } = useQuery({
    queryKey: ['orgs', orgId, 'request-definitions', 'preview', service.id, version, facilityId, role, departmentId, sent],
    queryFn: () => unwrap(api.POST('/api/v1/orgs/{orgId}/request-definitions/{id}/draft/preview', {
      params: { path: { orgId, id: service.id } },
      body: { facilityId: facilityId ?? '', role, departmentId, answers: JSON.parse(sent) as ReturnType<typeof sendable> },
    })),
    enabled: facilityId !== undefined,
    placeholderData: keepPreviousData,
  });
  const fields = new Map(allFields(definition).map((field) => [field.id, field]));
  const states = (data?.evaluation.fields ?? []).map((state) => {
    const [field, answer] = [fields.get(state.fieldId), answers[state.fieldId]];
    return field && answer && hasContent(answer) && state.isVisible ? { ...state, fault: faultOf(field, answer) ?? state.fault } : state;
  });
  const open = states.filter(({ isVisible, fault }) => isVisible && fault).length;
  return (
    <VStack gap={5}>
      <Text color="secondary">{t('requestCatalog.previewHelp')}</Text>
      <HStack gap={3} wrap="wrap" vAlign="end">
        <Selector
          label={t('requestCatalog.facility')}
          placeholder={t('common.choose')}
          {...(facilityId && { value: facilityId })}
          options={facilities.map(({ id, name }) => ({ value: id, label: name }))}
          onChange={setFacility}
        />
        <Selector
          label={t('requestCatalog.role')}
          value={role}
          options={ROLES.map((value) => ({ value, label: t(`members.${value}`) }))}
          onChange={(value) => setRole(oneOf(ROLES, value) ?? role)}
        />
        <Selector
          label={t('departments.department')}
          placeholder={t('requestCatalog.noDepartment')}
          value={departmentId}
          options={(departments ?? []).map(({ id, path, name }) => ({ value: id, label: fullName(path, name) }))}
          onChange={setDepartmentId}
          hasClear
          hasSearch
        />
      </HStack>
      <ProblemBanner error={error ?? treeError ?? departmentsError} />
      {tree && !facilityId && <EmptyState title={t('requestCatalog.noFacilities')} description={t('requestCatalog.noFacilitiesHelp')} />}
      {!data && !error && !treeError && (!tree || facilityId) && <Spinner label={t('common.loading')} />}
      {data && (
        <Banner
          role="status" status={data.isOffered ? 'success' : 'warning'} container="card"
          title={t(data.isOffered ? 'requestCatalog.isOffered' : 'requestCatalog.isNotOffered')}
        />
      )}
      {data && (
        <Card maxWidth={PHONE_WIDTH} width="100%">
          <VStack gap={5}>
            <Heading level={3} accessibilityLevel={2}>{service.title}</Heading>
            {service.description && <Text>{service.description}</Text>}
            <FormFields definition={definition} states={states} answers={answers} isChecked={isChecked} onChange={setAnswers} />
            {isChecked && (
              <Banner
                role="status" status={open > 0 ? 'info' : 'success'} container="card"
                title={open > 0 ? t('requestCatalog.stillOpen', { count: open }) : t('requestCatalog.complete')}
              />
            )}
            <HStack gap={2} wrap="wrap">
              <Button label={t('requestCatalog.check')} variant="primary" onClick={() => setIsChecked(true)} />
              <Button
                label={t('requestCatalog.restart')} variant="ghost"
                onClick={() => {
                  setAnswers({});
                  setIsChecked(false);
                }}
              />
            </HStack>
          </VStack>
        </Card>
      )}
    </VStack>
  );
}

/** Shows the saved draft as a person with a role would see it at a facility. Nothing is stored. */
export default function PreviewPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const service = useService(id);
  const draft = useDraft(id);
  const error = service.error ?? draft.error;
  return (
    <Page
      title={service.data ? t('requestCatalog.previewTitle', { name: service.data.title }) : t('requestCatalog.preview')}
      actions={(
        <>
          <Link href={draftAddress(id)}>{t('requestCatalog.editDraft')}</Link>
          <Link href={serviceAddress(id)}>{t('requestCatalog.toService')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!error && !(service.data && draft.data) && <Spinner label={t('common.loading')} />}
      {service.data && draft.data && <TryOut service={service.data} draft={draft.data} />}
    </Page>
  );
}
