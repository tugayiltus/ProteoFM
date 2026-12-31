import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Selector, type SelectorProps } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed, isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { PeoplePicker } from '../members/PeoplePicker';
import { useMemberName } from '../members/members';
import { useAllShifts } from '../workforce/workforce';
import { HOURS, type Address, type OperationQuestion } from './filter';
import type { OperationViewItem } from './operationViews';
import { useHourText } from './useHourText';

type Refusal = SelectorProps['status'];
interface Props { view: OperationViewItem; address: Address; question: OperationQuestion; refused: (name: string) => Refusal | undefined }

/** The shifts of the chosen site. */
function ShiftFilter({ site, question, address, refused }: Omit<Props, 'view'> & { site: string }) {
  const { t } = useTranslation();
  const { data: shifts, error } = useAllShifts(site);
  const status = refused('shiftId');
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        label={t('operationViews.column.Shift')}
        value={question.shiftId}
        placeholder={t('operationViews.anyShift')}
        options={(shifts ?? []).map(({ id, name }) => ({ value: id, label: name }))}
        onChange={(value) => address.change('shift', value)}
        hasClear
        {...(status && { status })}
      />
    </>
  );
}

function PersonFilter({ question, address }: Pick<Props, 'question' | 'address'>) {
  const { t } = useTranslation();
  const name = useMemberName(question.assigneeId);
  return (
    <PeoplePicker
      label={t('workOrders.responsible')}
      chosen={question.assigneeId ? [{ id: question.assigneeId, name: name ?? t('procedures.contents.unknownPerson'), isActive: true }] : []}
      onChange={([next]) => address.change('person', next?.id ?? null)}
      isSingle
    />
  );
}

/** The filters that a person needs less often. They stand open when one of them is chosen, so that no filter works unseen. */
export function MoreOperationFilters(props: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const hourText = useHourText();
  const { view: { filters }, question, address, refused } = props;
  const [isOpen, setIsOpen] = useState(question.hour !== null || question.shiftId !== null || question.assigneeId !== null);
  const site = question.facilityId;
  // The server answers about a shift and about a person only to whoever may see them.
  const canChooseShift = filters.includes('Shift') && site !== null && isAllowedIn(account, 'ManageWorkOrders', site);
  const canChoosePerson = filters.includes('Assignee') && isAllowed(account, 'ViewMembers');
  const status = refused('hour');
  return (filters.includes('Hour') || canChooseShift || canChoosePerson) && (
    <Collapsible trigger={t('workOrders.moreFilters')} isOpen={isOpen} onOpenChange={setIsOpen}>
      {isOpen && (
        <VStack gap={3}>
          <HStack gap={3} wrap="wrap" vAlign="end">
            {filters.includes('Hour') && (
              <Selector
                label={t('operationViews.column.Hour')}
                value={question.hour === null ? null : String(question.hour)}
                placeholder={t('operationViews.anyHour')}
                options={HOURS.map((hour) => ({ value: String(hour), label: hourText(hour) }))}
                onChange={(value) => address.change('hour', value)}
                hasClear
                {...(status && { status })}
              />
            )}
            {canChooseShift && <ShiftFilter {...props} site={site} />}
          </HStack>
          {canChoosePerson && <PersonFilter question={question} address={address} />}
        </VStack>
      )}
    </Collapsible>
  );
}
