import { createReorderable } from '@astryxdesign/core';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { TextInputProps } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { moveTo } from '../requestCatalog/form';
import { MAX_APPROVERS, type Rule } from './routing';

type Approver = NonNullable<Rule['result']['approvers']>[number];

interface Props {
  approvers: readonly Approver[];
  people: readonly PersonItem[] | undefined;
  site: string | null;
  status: TextInputProps['status'];
  onChange: (approvers: Approver[]) => void;
}

/** Who has to agree before the planners decide, one after the other, and how long each of them has. */
export function Approvers({ approvers, people, site, status, onChange }: Props) {
  const { t } = useTranslation();
  const personOf = (id: string): PersonItem => (
    people?.find((person) => person.id === id) ?? { id, name: t(people ? 'requestRouting.gone' : 'common.loading'), isActive: true }
  );
  const rows = approvers.map((approver) => ({ ...approver, id: approver.approverId }));
  return (
    <VStack gap={4}>
      <Heading level={4} accessibilityLevel={3}>{t('requestRouting.approvers')}</Heading>
      <PeoplePicker
        label={t('requestRouting.chosenApprovers')}
        help={t('requestRouting.approversHelp', { count: MAX_APPROVERS })}
        emptyText={t('requestRouting.noApprovers')}
        chosen={approvers.map(({ approverId }) => personOf(approverId))}
        onChange={(next) => onChange(next.map(({ id }) => (
          approvers.find(({ approverId }) => approverId === id) ?? { approverId: id, allowedMinutes: null }
        )))}
        {...(site && { worksIn: site })}
        {...(status && { status })}
      />
      {rows.length > 0 && (
        <List
          header={<Text weight="semibold">{t('requestRouting.approverOrder')}</Text>}
          aria-label={t('requestRouting.approverOrder')}
          hasDividers
          reorderable={createReorderable({
            onReorder: ({ key, to }) => onChange(moveTo(rows, key, to).map(({ approverId, allowedMinutes }) => ({ approverId, allowedMinutes: allowedMinutes ?? null }))),
          })}
        >
          {rows.map(({ id, allowedMinutes }) => {
            const { name } = personOf(id);
            return (
              <ListItem
                key={id}
                itemKey={id}
                label={name}
                description={<Text type="supporting">{typeof allowedMinutes === 'number' ? t('requestRouting.within', { count: allowedMinutes }) : t('requestRouting.noLimit')}</Text>}
              />
            );
          })}
        </List>
      )}
      {rows.map(({ id, allowedMinutes }) => (
        <EditorNumberInput
          key={id}
          label={t('requestRouting.allowed', { name: personOf(id).name })}
          description={t('requestRouting.allowedHelp')}
          value={allowedMinutes ?? null}
          min={1}
          isIntegerOnly
          hasClear
          onChange={(next) => onChange(approvers.map((approver) => (approver.approverId === id ? { ...approver, allowedMinutes: next } : approver)))}
        />
      ))}
    </VStack>
  );
}
