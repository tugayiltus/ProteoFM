import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { PhoneInput } from '../phones/PhoneInput';

type PhoneState = components['schemas']['PhoneState'];
type OnChange = (state: PhoneState) => void;

const phoneKey = ['profile', 'phone'] as const;

/** Stores a number without a confirmation. The server sends a code to it, also for the same number once more. */
const sendCode = (phone: string) => unwrap(api.PUT('/api/v1/profile/phone', { body: { phone } }));

function NumberForm({ onChange, onCancel }: { onChange: OnChange; onCancel?: (() => void) | undefined }) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { phone: '' },
    required: ['phone'],
    submit: async ({ phone }) => onChange(await sendCode(phone.trim())),
  });
  const change = (phone: string) => {
    form.reset();
    form.set('phone', phone);
  };
  return (
    <form {...form.formProps}>
      <VStack gap={4}>
        <ProblemBanner error={form.error} />
        <PhoneInput {...form.field('phone')} onChange={change} autoComplete="tel" />
        <HStack gap={2} wrap="wrap">
          <Button label={t('phone.sendCode')} type="submit" isLoading={form.isPending} />
          {onCancel && <Button label={t('common.cancel')} variant="ghost" onClick={onCancel} />}
        </HStack>
      </VStack>
    </form>
  );
}

interface CodeProps { phone: string; onAsk: () => void; onChange: OnChange }

function CodeForm({ phone, onAsk, onChange }: CodeProps) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { code: '' },
    required: ['code'],
    submit: async ({ code }) => onChange(await unwrap(api.POST('/api/v1/profile/phone/confirm', { body: { code: code.trim() } }))),
  });
  const again = useMutation({
    mutationFn: () => sendCode(phone),
    onMutate: () => {
      form.reset();
      onAsk();
    },
    onSuccess: onChange,
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4}>
        <ProblemBanner error={form.error ?? again.error} />
        <TextInput
          {...form.field('code')}
          label={t('phone.code')}
          description={t('phone.codeHelp')}
          autoComplete="one-time-code"
          inputMode="numeric"
        />
        <HStack gap={2} wrap="wrap">
          <Button label={t('profile.phoneConfirm')} type="submit" variant="primary" isLoading={form.isPending} />
          <Button label={t('phone.sendAgain')} variant="ghost" isLoading={again.isPending} onClick={() => again.mutate()} />
        </HStack>
      </VStack>
    </form>
  );
}

function PhoneSettings({ state }: { state: PhoneState }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const [isChanging, setIsChanging] = useState(false);
  const [done, setDone] = useState<string>();
  const { isAvailable, isConfirmed, number } = state;
  const isTyping = number === null || isChanging;
  // Each of these steps takes away the button that has started it.
  useFocusAfter(isTyping);
  useFocusAfter(!isTyping);
  useFocusAfter(!isConfirmed);

  const onChange = (next: PhoneState) => {
    client.setQueryData(phoneKey, next);
    setIsChanging(false);
    if (next.isConfirmed) {
      setDone(isConfirmed ? undefined : t('profile.phoneDone'));
    } else {
      setDone(next.number === null ? undefined : t('phone.codeSent', { phone: next.number }));
    }
  };
  // The message goes away first, so a screen reader reads the next one although it has the same words.
  const clearDone = () => setDone(undefined);
  const startChange = () => {
    clearDone();
    setIsChanging(true);
  };
  const remove = async () => onChange(await unwrap(api.DELETE('/api/v1/profile/phone')));
  return (
    <SettingsGroup title={t('profile.phone')} help={t('profile.phoneHelp')}>
      {done !== undefined && <Done text={done} />}
      {isTyping
        ? <NumberForm onChange={onChange} onCancel={number === null ? undefined : () => setIsChanging(false)} />
        : (
          <>
            <TextInput
              label={t('phone.number')}
              value={number}
              description={t(isConfirmed ? 'profile.phoneConfirmed' : 'profile.phoneOpen')}
              isReadOnly
            />
            {isAvailable && !isConfirmed && <CodeForm key={number} phone={number} onAsk={clearDone} onChange={onChange} />}
            <HStack gap={2} wrap="wrap">
              {isAvailable && <Button label={t('profile.phoneChange')} onClick={startChange} />}
              <ConfirmButton label={t('profile.phoneRemove')} question={t('profile.phoneRemoveQuestion')} onConfirm={remove} />
            </HStack>
          </>
        )}
    </SettingsGroup>
  );
}

/** The own phone number. Without text messages there is nothing to confirm, so only an old number can be removed. */
export function PhoneGroup() {
  const { data, error } = useQuery({ queryKey: phoneKey, queryFn: () => unwrap(api.GET('/api/v1/profile/phone')) });
  if (!data) {
    return <ProblemBanner error={error} />;
  }

  return data.isAvailable || data.number !== null ? <PhoneSettings state={data} /> : null;
}
