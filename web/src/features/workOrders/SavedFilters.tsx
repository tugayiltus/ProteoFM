import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useKeepFilter, useSavedFilters, type SavedFilterItem } from './keptFilters';
import { isSavable, savedAddress, savedOf, savedParameters, type SavedWorkFilter, type WorkFilter } from './workFilter';
import { WORK_ORDERS_ADDRESS } from './workOrders';

/** Asks for the name of a filter, for a new one or for one that is kept already. */
function NameDialog({ saved, filter, onSaved, onClose }: {
  saved: SavedFilterItem | null; filter: SavedWorkFilter; onSaved: (created: SavedFilterItem | null) => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const { create, change, refresh } = useKeepFilter();
  // A list that is read again meanwhile must not change what a second try sends.
  const [start] = useState({ saved, filter });
  const form = useForm({
    initial: { name: start.saved?.name ?? '' },
    required: ['name'],
    submit: async ({ name }) => {
      const kept = name.trim();
      if (start.saved) {
        await change(start.saved, kept, start.saved.filter);
        onSaved(null);
      } else {
        onSaved(await create(kept, start.filter));
      }
    },
  });
  return (
    <EditDialog
      title={t(saved ? 'savedFilters.rename' : 'savedFilters.save')}
      error={form.error}
      isUnsaved={form.isUnsaved && !form.isDone}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextInput {...form.field('name')} label={t('savedFilters.name')} description={t('savedFilters.nameHelp')} />
      </form>
    </EditDialog>
  );
}

/** The filters that a person keeps under a name: to open, to change and to delete. */
export function SavedFilters({ address, filter }: { address: ReturnType<typeof useAddressFilter>; filter: WorkFilter }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { data, error } = useSavedFilters();
  const { change, remove } = useKeepFilter();
  const [open, setOpen] = useState<'create' | 'rename' | null>(null);
  const view = address.text('view');
  const saved = data?.find(({ id }) => id === address.id('saved')) ?? null;
  const choice = useRef<HTMLButtonElement>(null);
  useFocusAfter(saved !== null, choice);
  const show = (item: SavedFilterItem) => void navigate(savedAddress(item, view), { replace: true });
  const current = savedOf(filter);
  const replace = useMutation({ mutationFn: (item: SavedFilterItem) => change(item, item.name, current) });
  const written = (kept: SavedWorkFilter) => JSON.stringify(savedParameters(kept));
  const isChanged = saved !== null && written(saved.filter) !== written(current);
  const hasDueDays = filter.dueFrom !== null || filter.dueUntil !== null;
  return (
    <VStack gap={2} role="group" aria-label={t('savedFilters.title')}>
      <ProblemBanner error={error ?? replace.error} />
      <Unconfirmed error={replace.error} />
      <HStack gap={2} wrap="wrap" vAlign="end">
        <Selector
          ref={choice}
          label={t('savedFilters.title')}
          value={saved?.id ?? null}
          placeholder={t(data?.length === 0 ? 'savedFilters.none' : 'savedFilters.choose')}
          options={(data ?? []).map(({ id, name }) => ({ value: id, label: name }))}
          onChange={(id) => {
            const next = data?.find((item) => item.id === id);
            if (next) {
              show(next);
            } else {
              void navigate(view ? `${WORK_ORDERS_ADDRESS}?${new URLSearchParams({ view })}` : WORK_ORDERS_ADDRESS, { replace: true });
            }
          }}
          hasClear
          hasSearch
        />
        {isSavable(filter) && <Button label={t('savedFilters.save')} onClick={() => setOpen('create')} />}
        {saved && isChanged && isSavable(filter) && (
          <Button label={t('savedFilters.replace', { name: saved.name })} isLoading={replace.isPending} onClick={() => replace.mutate(saved)} />
        )}
        {saved && <Button label={t('savedFilters.rename')} variant="ghost" onClick={() => setOpen('rename')} />}
        {saved && (
          <ConfirmButton
            label={t('savedFilters.delete')}
            question={t('savedFilters.question', { name: saved.name })}
            subject={saved.id}
            onConfirm={async () => {
              await remove(saved);
              address.change('saved', null);
            }}
          />
        )}
      </HStack>
      {hasDueDays && isSavable(filter) && <Text type="supporting" color="secondary">{t('savedFilters.withoutDueDays')}</Text>}
      {open && (
        <NameDialog
          saved={open === 'rename' ? saved : null}
          filter={current}
          onSaved={(created) => {
            setOpen(null);
            if (created) {
              address.change('saved', created.id);
            }
          }}
          onClose={() => setOpen(null)}
        />
      )}
    </VStack>
  );
}
