import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState, type SyntheticEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Page } from '../../shell/Page';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Camera } from './Camera';
import { readLabelCode, resolveAddress } from './labels';

/** Finds an asset by its label, with the camera or by typing the code. */
export default function ScanPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const form = useRef<HTMLFormElement>(null);
  const [text, setText] = useState('');
  const [isWrong, setIsWrong] = useState(false);
  const [isForeign, setIsForeign] = useState(false);

  const openLabel = (found: string) => {
    const code = readLabelCode(found);
    if (code !== null) {
      void navigate(resolveAddress(code));
    }

    return code !== null;
  };
  const scan = (found: string) => {
    const isLabel = openLabel(found);
    setIsForeign(!isLabel);
    return isLabel;
  };
  const submit = (event: SyntheticEvent) => {
    event.preventDefault();
    if (!openLabel(text)) {
      setIsWrong(true);
      form.current?.querySelector('input')?.focus();
    }
  };

  return (
    <Page title={t('labels.scanTitle')}>
      <SettingsGroup title={t('labels.camera')} help={t('labels.cameraHelp')}>
        {isForeign && <Banner role="alert" status="warning" container="card" title={t('labels.foreign')} />}
        <Camera onText={scan} />
      </SettingsGroup>
      <SettingsGroup title={t('labels.type')} help={t('labels.typeHelp')}>
        <form ref={form} onSubmit={submit} noValidate>
          <VStack gap={4}>
            <TextInput
              label={t('labels.typed')}
              value={text}
              onChange={(value) => {
                setText(value);
                setIsWrong(false);
              }}
              autoComplete="off"
              size="lg"
              {...(isWrong && { status: { type: 'error' as const, message: t('labels.wrong') } })}
            />
            <HStack><Button label={t('labels.open')} type="submit" size="lg" /></HStack>
          </VStack>
        </form>
      </SettingsGroup>
    </Page>
  );
}
