import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { FieldStatus } from '@astryxdesign/core/FieldStatus';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';

interface Props {
  label: string;
  person: PersonItem | null;
  onChange: (person: PersonItem | null) => void;
  /** Only people who may work in this site can be chosen. */
  site: string;
  /** Whoever may not see the members keeps the present choice. */
  canChoose: boolean;
  status: ReturnType<Form<string>['field']>['status'];
}

/** One person with a task for an asset. The search opens on demand, because a form has three of these. */
export function PersonField({ label, person, onChange, site, canChoose, status }: Props) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const picker = useRef<HTMLElement>(null);
  // The button that opened the search is gone, so the focus goes on to the search.
  useEffect(() => {
    if (isOpen) {
      picker.current?.querySelector('input')?.focus();
    }
  }, [isOpen]);
  if (canChoose && (isOpen || status)) {
    return (
      <VStack ref={picker}>
        <PeoplePicker
          label={label}
          chosen={person ? [person] : []}
          onChange={([chosen]) => onChange(chosen ?? null)}
          isSingle
          worksIn={site}
          {...(status && { status })}
        />
      </VStack>
    );
  }

  return (
    <VStack gap={1}>
      <Text weight="semibold">{label}</Text>
      <HStack gap={2} vAlign="center" wrap="wrap">
        <Text>{person?.name ?? t('people.nobody')}</Text>
        {person?.isActive === false && <Badge label={t('people.closed')} />}
        {/* Someone who lost the role at the site stops every change of the card, so taking this person off is always possible. */}
        {status && person && (
          <Button label={t('people.remove', { name: person.name })} onClick={() => onChange(null)}>{t('common.remove')}</Button>
        )}
        {canChoose && <Button label={t('assets.choosePerson', { role: label })} onClick={() => setIsOpen(true)}>{t('common.choose')}</Button>}
      </HStack>
      {status && <FieldStatus {...status} variant="detached" />}
    </VStack>
  );
}
