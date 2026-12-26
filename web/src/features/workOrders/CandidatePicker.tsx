import type { TextInputProps } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useDebounced } from '../../shell/useDebounced';
import { PeopleChoice, type PeopleQuestion, type PersonItem } from '../members/PeoplePicker';
import { useCandidates, type CandidatePurpose } from './commentQueries';

interface Props {
  workOrderId: string;
  purpose: CandidatePurpose;
  label: string;
  help: string;
  chosen: readonly PersonItem[];
  onChange: (people: PersonItem[]) => void;
  status: TextInputProps['status'];
}

/** Chooses among the people who see the work. */
export function CandidatePicker({ workOrderId, purpose, status, ...choice }: Props) {
  const { t } = useTranslation();
  const [question, ask] = useState<PeopleQuestion>({ search: '', page: 1 });
  const { data, error } = useCandidates(workOrderId, purpose, { search: useDebounced(question.search), page: question.page });
  return (
    <PeopleChoice
      {...choice}
      {...(status && { status })}
      emptyText={t('people.nobody')}
      question={question}
      onAsk={ask}
      found={data}
      error={error}
    />
  );
}
