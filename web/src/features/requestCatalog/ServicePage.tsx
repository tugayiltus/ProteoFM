import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Icon } from '@astryxdesign/core/Icon';
import { Layout, LayoutContent } from '@astryxdesign/core/Layout';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { fullName } from '../departments/departments';
import { useLocationTree } from '../locations/locations';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { FormFields } from './FormFields';
import { ServiceState } from './RequestCatalogPage';
import { ServiceDialog } from './ServiceDialog';
import { StepDialog } from './StepDialog';
import {
  CATALOG_ADDRESS, draftAddress, previewAddress, useAllDepartments, useDraft, useService, useVersion, useVersions, type ServiceItem, type Step,
} from './catalog';
import { faultsOf } from './draftFaults';
import { allFields } from './form';
import { iconOf } from './icons';
import { inTreeOrder } from './tree';

const DIALOG_WIDTH = 640;

function Settings({ service }: { service: ServiceItem }) {
  const { t } = useTranslation();
  const { data: tree, error: treeError } = useLocationTree();
  const { data: departments, error: departmentsError } = useAllDepartments();
  const { data: categories, error: categoriesError } = useAllRequestCategories();
  const category = inTreeOrder(categories ?? []).find((one) => one.category.id === service.categoryId);
  const facilities = (tree ?? []).filter(({ id }) => service.facilityIds.includes(id)).map(({ name }) => name);
  const chosen = (departments ?? []).filter(({ id }) => service.departmentIds.includes(id)).map(({ path, name }) => fullName(path, name));
  return (
    <VStack gap={4}>
      <ProblemBanner error={treeError ?? departmentsError ?? categoriesError} />
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requestCatalog.category')}>{category ? placeName([...category.path, category.category.name]) : '–'}</MetadataListItem>
        <MetadataListItem label={t('requests.description')}>{service.description || '–'}</MetadataListItem>
        <MetadataListItem label={t('requestCatalog.icon')}><Icon icon={iconOf(service.icon)} /></MetadataListItem>
        <MetadataListItem label={t('requestCatalog.position')}>{service.position}</MetadataListItem>
        <MetadataListItem label={t('requestCatalog.facilities')}>
          {service.facilityIds.length > 0 ? facilities.join(', ') : t('requestCatalog.everyFacility')}
        </MetadataListItem>
        <MetadataListItem label={t('requestCatalog.departments')}>
          {service.departmentIds.length > 0 ? chosen.join('; ') : t('requestCatalog.everyDepartment')}
        </MetadataListItem>
      </MetadataList>
    </VStack>
  );
}

/** One published version, only to read. */
function VersionDialog({ id, number, onClose }: { id: string; number: number; onClose: () => void }) {
  const { t } = useTranslation();
  const { data, error } = useVersion(id, number);
  // Every field is shown here, whatever its conditions say.
  const states = data ? allFields(data.definition).map((field) => ({ fieldId: field.id, isVisible: true, isRequired: field.isRequired ?? false, fault: null })) : [];
  return (
    <Dialog isOpen onOpenChange={onClose} width={DIALOG_WIDTH}>
      <Layout
        header={<DialogHeader title={t('requestCatalog.versionNumber', { number })} {...(data && { subtitle: data.title })} onOpenChange={onClose} />}
        content={(
          <LayoutContent>
            <VStack gap={5}>
              <ProblemBanner error={error} />
              {!data && !error && <Spinner label={t('common.loading')} />}
              <Text color="secondary">{t('requestCatalog.versionHelp')}</Text>
              {data && <FormFields definition={data.definition} states={states} answers={{}} isChecked={false} onChange={() => undefined} />}
            </VStack>
          </LayoutContent>
        )}
      />
    </Dialog>
  );
}

function Versions({ service }: { service: ServiceItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<number | null>(null);
  const { data, error } = useVersions(service.id, page);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('requestCatalog.noVersions')}</Text>}
      {data && data.total > 0 && (
        <List aria-label={t('requestCatalog.versions')} hasDividers>
          {data.items.map(({ number, title, publishedAt }) => (
            <ListItem
              key={number}
              label={t('requestCatalog.versionNumber', { number })}
              description={<Text type="supporting">{`${title} · ${dateTime(publishedAt)}`}</Text>}
              onClick={() => setOpen(number)}
              {...(number === service.publishedNumber && { endContent: <Badge variant="success" label={t('requestCatalog.newest')} /> })}
            />
          ))}
        </List>
      )}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('requestCatalog.versions') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
      {open !== null && <VersionDialog id={service.id} number={open} onClose={() => setOpen(null)} />}
    </>
  );
}

function Details({ service }: { service: ServiceItem }) {
  const { t } = useTranslation();
  const draft = useDraft(service.id);
  const [isEditing, setIsEditing] = useState(false);
  // The number lets the same step be asked for again after a refusal.
  const [step, setStep] = useState<{ name: Step; visit: number } | null>(null);
  const [done, setDone] = useState<Step | null>(null);
  const ask = (name: Step) => {
    setDone(null);
    setStep((last) => ({ name, visit: (last?.visit ?? 0) + 1 }));
  };
  const faults = draft.data ? faultsOf(draft.data).length : 0;
  return (
    <VStack gap={6}>
      {done && <Done text={t(`requestCatalog.step.${done}.done`)} />}
      {step && (
        <StepDialog
          key={step.visit} step={step.name} service={service}
          onDone={() => {
            setDone(step.name);
            setStep(null);
          }}
          onClose={() => setStep(null)}
        />
      )}
      <SettingsGroup title={t('requestCatalog.settings')} help={t('requestCatalog.settingsHelp')}>
        <Settings service={service} />
        {service.isActive && <HStack><Button label={t('requestCatalog.editSettings')} onClick={() => setIsEditing(true)} /></HStack>}
      </SettingsGroup>
      <SettingsGroup title={t('requestCatalog.form')} help={t('requestCatalog.editorHelp')}>
        <ProblemBanner error={draft.error} />
        {service.isActive && draft.data && (
          <>
            <Text>{faults > 0 ? t('requestCatalog.hasFaults', { count: faults }) : t('requestCatalog.fieldCount', { count: allFields(draft.data.definition).length })}</Text>
            <HStack gap={3} wrap="wrap" vAlign="center">
              <Link href={draftAddress(service.id)}>{t('requestCatalog.editDraft')}</Link>
              {faults === 0 && <Link href={previewAddress(service.id)}>{t('requestCatalog.previewDraft')}</Link>}
              <Button
                label={t('requestCatalog.step.publish.action')} variant="primary" isDisabled={faults > 0 || draft.isFetching}
                onClick={() => ask('publish')}
              />
            </HStack>
          </>
        )}
        {!service.isActive && <Text>{t('requestCatalog.isArchived')}</Text>}
      </SettingsGroup>
      <SettingsGroup title={t('requestCatalog.versions')} help={t('requestCatalog.versionsHelp')}>
        <Versions service={service} />
      </SettingsGroup>
      <SettingsGroup title={t('requestCatalog.availability')} help={t('requestCatalog.availabilityHelp')}>
        <HStack>
          {service.isActive
            ? <Button label={t('requestCatalog.step.archive.action')} variant="destructive" onClick={() => ask('archive')} />
            : <Button label={t('requestCatalog.step.activate.action')} onClick={() => ask('activate')} />}
        </HStack>
      </SettingsGroup>
      {isEditing && <ServiceDialog service={service} onClose={() => setIsEditing(false)} />}
    </VStack>
  );
}

/** One service: its settings, its draft and its published versions. */
export default function ServicePage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useService(id);
  return (
    <Page title={data?.title ?? t('requestCatalog.service')} actions={<Link href={CATALOG_ADDRESS}>{t('requestCatalog.toCatalog')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <HStack><ServiceState service={data} /></HStack>
          <Details service={data} />
        </>
      )}
    </Page>
  );
}
