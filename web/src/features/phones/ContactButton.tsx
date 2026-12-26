import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { canPickContact, pickNumbers } from './contacts';

/** Takes over one number of a contact. Without it, or after a refusal, the number is typed. */
export function ContactButton({ onNumber }: { onNumber: (number: string) => void }) {
  const { t } = useTranslation();
  const pick = useMutation({
    mutationFn: pickNumbers,
    onSuccess: (numbers) => {
      if (numbers?.length === 1) {
        numbers.forEach(onNumber);
      }
    },
  });
  if (!canPickContact()) {
    return null;
  }

  const numbers = pick.data ?? [];
  return (
    <>
      <HStack><Button label={t('phone.pick')} isLoading={pick.isPending} onClick={() => pick.mutate()} /></HStack>
      {pick.isError && <Banner role="alert" status="warning" container="card" title={t('phone.pickFailed')} />}
      {pick.data?.length === 0 && <Banner role="alert" status="warning" container="card" title={t('phone.pickEmpty')} />}
      {numbers.length > 1 && (
        <Selector
          label={t('phone.pickOne')}
          value=""
          placeholder={t('common.choose')}
          options={numbers}
          onChange={(number) => {
            onNumber(number);
            pick.reset();
          }}
        />
      )}
    </>
  );
}
