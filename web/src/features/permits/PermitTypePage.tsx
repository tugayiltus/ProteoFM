import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useTitleAfter } from '../../shell/useTitleAfter';
import { typeName } from '../workCatalog/workCatalog';
import { PermitTermsDialog } from './PermitTermsDialog';
import { PermitTermsView } from './PermitTermsView';
import { PermitTypeDialog } from './PermitTypeDialog';
import { PermitTypeNeedsDialog } from './PermitTypeNeedsDialog';
import { PERMIT_TYPES_ADDRESS, usePermitType, usePermitTypeSteps, usePermitTypeVersions, type PermitTypeDetails } from './permitTypes';
import { permitTypeName } from './permits';

/** The published versions. An old permit still has the terms of its own one. */
function Versions({ id }: { id: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = usePermitTypeVersions(id, page);
  return (
    <SettingsGroup title={t('permitTypes.versions')} help={t('permitTypes.versionsHelp')}>
      <ProblemBanner error={error} />
      {data?.total === 0 && <Text color="secondary">{t('permitTypes.unpublished')}</Text>}
      {data && data.items.length > 0 && (
        <List aria-label={t('permitTypes.versions')} hasDividers>
          {data.items.map(({ number, publishedAt, publishedByName }) => (
            <ListItem
              key={number}
              label={t('permitTypes.versionNumber', { number })}
              description={<Text type="supporting">{`${publishedByName ?? t('workPage.formerMember')}, ${dateTime(publishedAt)}`}</Text>}
            />
          ))}
        </List>
      )}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('permitTypes.versions') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
    </SettingsGroup>
  );
}

function Needs({ requirements }: { requirements: PermitTypeDetails['requirements'] }) {
  const { t } = useTranslation();
  return requirements.length === 0 ? <Text color="secondary">{t('permitTypes.noNeeds')}</Text> : (
    <List aria-label={t('permitTypes.needs')} hasDividers>
      {requirements.map(({ id, workType, category }) => (
        <ListItem
          key={id}
          label={workType ? typeName(t, workType) : category?.name ?? '–'}
          description={<Text type="supporting">{t(workType ? 'approvals.workType' : 'requests.category')}</Text>}
        />
      ))}
    </List>
  );
}

function PermitType({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = usePermitType(id);
  const { publish } = usePermitTypeSteps();
  const [open, setOpen] = useState<'type' | 'terms' | 'needs' | null>(null);
  const [hasSaved, setHasSaved] = useState(false);
  const [isAsking, setIsAsking] = useState(false);
  useFocusAfter(open !== null);
  const show = (next: typeof open) => {
    setHasSaved(false);
    setOpen(next);
  };
  const close = () => setOpen(null);
  const saved = () => {
    setHasSaved(true);
    close();
  };
  const isPublished = data?.published !== null && JSON.stringify(data?.draft) === JSON.stringify(data?.published);
  // The button that published the version is gone with it.
  const thenTitle = useTitleAfter(isPublished);
  const publishing = useMutation({
    mutationFn: ({ version }: PermitTypeDetails['item']) => thenTitle(async () => {
      setHasSaved(false);
      await publish(id, { version });
      setHasSaved(true);
    }),
    onSettled: () => setIsAsking(false),
  });
  return (
    <Page
      title={data ? permitTypeName(t, data.item) : t('permits.type')}
      actions={(
        <>
          {data && <Button label={t('departments.edit')} onClick={() => show('type')} />}
          <Link href={PERMIT_TYPES_ADDRESS}>{t('permitTypes.title')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          {hasSaved && <Done text={t('common.saved')} />}
          {!data.item.isActive && <HStack><Badge label={t('teams.inactive')} /></HStack>}
          <SettingsGroup title={t('permitTypes.next')} help={t('permitTypes.nextHelp')}>
            <PermitTermsView terms={data.draft} canReadSkills />
            {isPublished && <Text color="secondary">{t('permitTypes.isPublished')}</Text>}
            <ProblemBanner error={publishing.error} />
            <Unconfirmed error={publishing.error} />
            <HStack gap={2} wrap="wrap">
              <Button label={t('permitTypes.write')} onClick={() => show('terms')} />
              {!isPublished && (
                <Button label={t('permitTypes.publish')} variant="primary" onClick={() => setIsAsking(true)} />
              )}
            </HStack>
          </SettingsGroup>
          <SettingsGroup title={t('permitTypes.needs')} help={t('permitTypes.needsHelp')}>
            <Needs requirements={data.requirements} />
            <HStack><Button label={t('permitTypes.changeNeeds')} onClick={() => show('needs')} /></HStack>
          </SettingsGroup>
          <Versions id={id} />
          <AlertDialog
            isOpen={isAsking && !isPublished}
            onOpenChange={setIsAsking}
            title={t('permitTypes.publish')}
            description={t('permitTypes.publishHelp')}
            actionLabel={t('permitTypes.publish')}
            actionVariant="primary"
            cancelLabel={t('common.cancel')}
            isActionLoading={publishing.isPending}
            onAction={() => publishing.mutate(data.item)}
          />
          {open === 'type' && <PermitTypeDialog edited={data.item} onSaved={saved} onClose={close} />}
          {open === 'terms' && <PermitTermsDialog type={data} onSaved={saved} onClose={close} />}
          {open === 'needs' && <PermitTypeNeedsDialog type={data} onSaved={saved} onClose={close} />}
        </VStack>
      )}
    </Page>
  );
}

/** One type: what the next version says, which work needs it, and its published versions. */
export default function PermitTypePage() {
  const { id = '' } = useParams();
  return <PermitType key={id} id={id} />;
}
