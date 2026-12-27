import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useRef, useState, type SyntheticEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { Camera } from '../labels/Camera';
import { readLabelCode } from '../labels/labels';
import { placeWorkAddress } from './rounds';

interface Props {
  /** Sends the code and answers with the inspection of the place. Without one the first try had arrived. */
  confirm: (code: string) => Promise<string | null>;
}

/** The label on the wall proves that the person is at the place. Whoever has no camera types its code. */
export function ConfirmPlace({ confirm }: Props) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const form = useRef<HTMLFormElement>(null);
  const [text, setText] = useState('');
  const [isWrong, setIsWrong] = useState(false);
  const [isForeign, setIsForeign] = useState(false);
  // The camera stops at a label. After a refusal it can be started again.
  const [attempt, setAttempt] = useState(0);
  const focusCode = () => form.current?.querySelector('input')?.focus();
  const begin = useMutation({
    mutationFn: async (code: string) => {
      const work = await confirm(code);
      if (work) {
        await navigate(placeWorkAddress(work));
      }
    },
    onError: () => {
      setAttempt((count) => count + 1);
      focusCode();
    },
  });
  const scan = (found: string) => {
    const code = readLabelCode(found);
    setIsForeign(code === null);
    if (code !== null && !begin.isPending) {
      begin.mutate(code);
    }

    return code !== null;
  };
  const submit = (event: SyntheticEvent) => {
    event.preventDefault();
    const code = readLabelCode(text);
    if (code === null) {
      setIsWrong(true);
      focusCode();
    } else if (!begin.isPending) {
      begin.mutate(code);
    }
  };
  return (
    <VStack gap={4}>
      <ProblemBanner error={begin.error} />
      <Unconfirmed error={begin.error} />
      {isForeign && <Banner role="alert" status="warning" container="card" title={t('labels.foreign')} />}
      <Camera key={attempt} onText={scan} />
      <form ref={form} onSubmit={submit} noValidate>
        <VStack gap={3}>
          <TextInput
            label={t('labels.typed')}
            description={t('cleaningRounds.typeHelp')}
            value={text}
            onChange={(value) => {
              setText(value);
              setIsWrong(false);
            }}
            autoComplete="off"
            size="lg"
            {...(isWrong && { status: { type: 'error' as const, message: t('labels.wrong') } })}
          />
          <HStack><Button label={t('cleaningRounds.confirm')} type="submit" size="lg" isLoading={begin.isPending} /></HStack>
        </VStack>
      </form>
    </VStack>
  );
}
