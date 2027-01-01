import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isConflict } from '../../api/queries';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { typeName, useAllWorkTypes } from '../workCatalog/workCatalog';
import { ConditionDialog } from './ConditionDialog';
import { ConditionList } from './ConditionList';
import { ConflictsBanner } from './ConflictsBanner';
import { VersionDialog } from './VersionDialog';
import {
  MOST_CONDITIONS, STAGES, useChangeRules, useFieldRules, useRuleVersion, useRuleVersions,
  type FieldCondition, type FieldRuleItem, type FieldStage,
} from './fieldRules';

type Open = { what: 'edit'; stage: FieldStage; condition: FieldCondition | null } | { what: 'remove'; condition: FieldCondition } | { what: 'publish' } | null;

/** The draft: every change is saved at once, and nothing counts for work before it is published. */
function Draft({ rules }: { rules: FieldRuleItem }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<Open>(null);
  const { workTypeId, version, conditions, faults, publishedNumber } = rules;
  const change = useChangeRules(workTypeId);
  const published = useRuleVersion(workTypeId, publishedNumber);
  const close = () => setOpen(null);
  const remove = useMutation({
    mutationFn: ({ id }: FieldCondition) => change.save(version, conditions.filter((one) => one.id !== id)),
    onSettled: close,
  });
  const publish = useMutation({ mutationFn: () => change.publish(version), onSettled: close });
  // Both lists come from the server in the same form, so the same text is the same rules.
  const isSame = JSON.stringify(published.data?.conditions) === JSON.stringify(conditions);
  const isPublished = publishedNumber !== null;
  const canPublish = version > 0 && faults.length === 0 && (isPublished ? published.isSuccess && !isSame : conditions.length > 0);
  const error = publish.error ?? remove.error;
  const reload = async () => {
    await change.refresh();
    publish.reset();
    remove.reset();
  };
  // The offer of the current version goes away with the error.
  useFocusAfter(isConflict(error));
  const save = (condition: FieldCondition) => change.save(version, conditions.some(({ id }) => id === condition.id)
    ? conditions.map((one) => (one.id === condition.id ? condition : one))
    : [...conditions, condition]);
  const status = () => {
    if (!isPublished) {
      return t('fieldRules.neverPublished');
    }

    return t(isSame ? 'fieldRules.isPublished' : 'fieldRules.isChanged', { number: publishedNumber });
  };
  return (
    <VStack gap={6}>
      <ProblemBanner error={published.error} />
      <ProblemBanner
        error={error}
        endContent={isConflict(error) ? <Button label={t('common.reload')} onClick={() => void reload()} /> : undefined}
      />
      <Unconfirmed error={error} />
      {publish.isSuccess && isSame && <Done text={t('fieldRules.published')} />}
      {faults.length > 0 && <Banner status="warning" container="card" title={t('fieldRules.faults', { count: faults.length })} />}
      <HStack gap={3} vAlign="center" wrap="wrap">
        {(!isPublished || published.isSuccess) && <Text role="status">{status()}</Text>}
        <Button
          label={t('fieldRules.publish')} variant="primary" isDisabled={!canPublish} isLoading={publish.isPending}
          onClick={() => setOpen({ what: 'publish' })}
        />
      </HStack>
      {STAGES.map((stage) => (
        <SettingsGroup key={stage} title={t(`fieldRules.stage.${stage}`)} help={t(`fieldRules.stageHelp.${stage}`)}>
          <ConditionList
            stage={stage}
            conditions={conditions}
            faults={faults}
            actionsOf={(condition) => [
              { label: t('departments.edit'), onClick: () => setOpen({ what: 'edit', stage, condition }) },
              { label: t('common.remove'), onClick: () => setOpen({ what: 'remove', condition }) },
            ]}
          />
          <HStack>
            <Button
              label={t('fieldRules.addTo', { stage: t(`fieldRules.stage.${stage}`) })}
              isDisabled={conditions.length >= MOST_CONDITIONS}
              onClick={() => setOpen({ what: 'edit', stage, condition: null })}
            />
          </HStack>
        </SettingsGroup>
      ))}
      {open?.what === 'edit' && (
        <ConditionDialog stage={open.stage} condition={open.condition} onSave={save} onReload={() => void change.refresh()} onClose={close} />
      )}
      <AlertDialog
        isOpen={open?.what === 'remove'}
        onOpenChange={close}
        title={t('fieldRules.removeTitle', { name: open?.what === 'remove' ? t(`fieldRules.kind.${open.condition.kind}`) : '' })}
        description={t('fieldRules.removeQuestion')}
        actionLabel={t('common.remove')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={remove.isPending}
        onAction={() => open?.what === 'remove' && remove.mutate(open.condition)}
      />
      <AlertDialog
        isOpen={open?.what === 'publish'}
        onOpenChange={close}
        title={t('fieldRules.publish')}
        description={t('fieldRules.publishQuestion')}
        actionLabel={t('fieldRules.publish')}
        actionVariant="primary"
        cancelLabel={t('common.cancel')}
        isActionLoading={publish.isPending}
        onAction={() => publish.mutate()}
      />
    </VStack>
  );
}

/** The versions that work was created with, the newest first. */
function Versions({ typeId }: { typeId: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { data, error } = useRuleVersions(typeId);
  const [shown, setShown] = useState<number | null>(null);
  return (
    <SettingsGroup title={t('fieldRules.versions')} help={t('fieldRules.versionsHelp')}>
      <ProblemBanner error={error} />
      {data?.length === 0 && <Text color="secondary">{t('fieldRules.noVersions')}</Text>}
      {data && data.length > 0 && (
        <List aria-label={t('fieldRules.versions')} hasDividers>
          {data.map(({ number, publishedAt, publishedByName }) => (
            <ListItem
              key={number}
              label={t('fieldRules.version', { number })}
              description={<Text type="supporting">{[dateTime(publishedAt), publishedByName].filter(Boolean).join(' · ')}</Text>}
              endContent={<Button label={t('fieldRules.showVersion', { number })} variant="ghost" onClick={() => setShown(number)} />}
            />
          ))}
        </List>
      )}
      {shown !== null && <VersionDialog typeId={typeId} number={shown} onClose={() => setShown(null)} />}
    </SettingsGroup>
  );
}

/** What work of a type asks for in the field, stage by stage. */
export default function FieldRulesPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const rules = useFieldRules(id);
  const types = useAllWorkTypes(true);
  const type = types.data?.find((one) => one.id === id);
  return (
    <Page
      title={type ? t('fieldRules.titleOf', { type: typeName(t, type) }) : t('fieldRules.title')}
      actions={<Link href="/admin/work-types">{t('workTypes.title')}</Link>}
    >
      <ProblemBanner error={rules.error ?? types.error} />
      <ConflictsBanner typeId={id} />
      {rules.isPending && <Spinner label={t('common.loading')} />}
      {rules.data && <Draft rules={rules.data} />}
      {rules.data && <Versions typeId={id} />}
    </Page>
  );
}
