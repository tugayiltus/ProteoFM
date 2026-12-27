import { Banner } from '@astryxdesign/core/Banner';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useSignedIn } from '../../shell/useSignedIn';
import { typeName, type WorkTypeItem } from '../workCatalog/workCatalog';
import { useRefreshWorkTypeLimits, type MemberWorkTypes } from './workTypeLimits';

interface Props { member: MemberWorkTypes; types: readonly WorkTypeItem[]; onClose: () => void }

/** Limits one person to some kinds of work, or opens all of them again. */
export function WorkTypeLimitDialog({ member, types, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshWorkTypeLimits();
  // What the person saw stays the base. A list that is read again meanwhile must not change the choice.
  const [start] = useState(member);
  const [first] = useState<ReadonlySet<string>>(() => new Set(member.workTypes.map(({ id }) => id)));
  const [isOpen, setIsOpen] = useState(first.size === 0);
  const [chosen, setChosen] = useState(first);
  const [isMissing, setIsMissing] = useState(false);
  const save = useMutation({
    mutationFn: () => unwrap(api.PUT('/api/v1/orgs/{orgId}/work-type-grants/{memberId}', {
      params: { path: { orgId, memberId: start.id } }, body: { version: start.version, workTypeIds: isOpen ? null : [...chosen] },
    })),
    onSuccess: async () => {
      await refresh();
      onClose();
    },
  });
  // A type out of use can stay in a limit, but nobody can be limited to it anew.
  const offered = types.filter(({ id, isActive }) => isActive || first.has(id))
    .map((type) => ({ id: type.id, name: typeName(t, type) }))
    .sort((one, other) => one.name.localeCompare(other.name));
  const isSame = isOpen === (first.size === 0) && (isOpen || (chosen.size === first.size && [...chosen].every((id) => first.has(id))));
  const change = (id: string, isChosen: boolean) => {
    setIsMissing(false);
    setChosen((current) => new Set(isChosen ? [...current, id] : [...current].filter((one) => one !== id)));
  };
  const send = () => {
    // Without any kind the person would see no work at all. That is what closing the access is for.
    if (!isOpen && chosen.size === 0) {
      setIsMissing(true);
      return;
    }

    save.mutate();
  };
  return (
    <EditDialog
      title={t('workTypeLimits.editTitle', { name: start.displayName })}
      subtitle={t('workTypeLimits.editHelp')}
      error={save.error}
      isUnsaved={!isSame && !save.isPending && !save.isSuccess}
      isSaving={save.isPending}
      onSave={send}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <VStack gap={4}>
        <CheckboxInput label={t('workTypeLimits.all')} description={t('workTypeLimits.allHelp')} value={isOpen} onChange={setIsOpen} />
        {!isOpen && (
          <VStack gap={2} role="group" aria-label={t('workTypeLimits.only')}>
            <Text weight="semibold">{t('workTypeLimits.only')}</Text>
            {isMissing && <Banner role="alert" status="error" container="card" title={t('workTypeLimits.missing')} />}
            {offered.map(({ id, name }) => (
              <CheckboxInput key={id} label={name} value={chosen.has(id)} onChange={(value) => change(id, value)} />
            ))}
          </VStack>
        )}
      </VStack>
    </EditDialog>
  );
}
