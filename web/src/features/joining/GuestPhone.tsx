import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { choiceOfDevice } from '../../i18n';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm, type Form } from '../../shell/useForm';
import { PhoneInput } from '../phones/PhoneInput';

type PhoneForm = Pick<Form<'phone' | 'phoneCode'>, 'field' | 'reset' | 'set' | 'values'>;

/** A number that a guest may add to the request, with the code that proves it. */
export function GuestPhone({ code, form }: { code: string; form: PhoneForm }) {
  const { t } = useTranslation();
  // The number is sent for its code before the request itself, so it has errors of its own.
  const asking = useForm({
    initial: { phone: '' },
    required: ['phone'],
    submit: ({ phone }) => unwrap(api.POST('/api/v1/join/phone-code', {
      body: { code, phone: phone.trim(), language: choiceOfDevice() ?? undefined },
    })),
  });
  const change = (phone: string) => {
    // Every answer so far was about another number.
    asking.reset();
    form.reset();
    asking.set('phone', phone);
    form.set('phone', phone);
    form.set('phoneCode', '');
  };
  const hasNumber = form.values.phone.trim() !== '';
  return (
    <>
      <PhoneInput
        {...form.field('phone')}
        {...asking.field('phone')}
        isRequired={false}
        onChange={change}
        autoComplete="tel"
        help={t('join.phoneHelp')}
        size="lg"
      />
      {hasNumber && (
        <>
          <ProblemBanner error={asking.error} />
          {asking.isDone && <Done text={t('phone.codeSent', { phone: form.values.phone.trim() })} />}
          <HStack>
            <Button
              label={t(asking.isDone ? 'phone.sendAgain' : 'phone.sendCode')}
              isLoading={asking.isPending}
              onClick={() => void asking.send()}
            />
          </HStack>
          <TextInput
            {...form.field('phoneCode')}
            label={t('phone.code')}
            description={t('phone.codeHelp')}
            autoComplete="one-time-code"
            size="lg"
          />
        </>
      )}
    </>
  );
}
