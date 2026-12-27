import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { isFieldError } from '../../shell/useForm';
import { DepartmentPicker } from '../assets/RecordPicker';
import { CALL_CHANNELS } from './fieldService';
import type { CallField, useCallFields } from './useCallFields';

/** Who called and where to go. The number has a field of its own, because only that field is protected. */
export function CallFields({ call }: { call: ReturnType<typeof useCallFields> }) {
  const { t } = useTranslation();
  const statusOf = (name: CallField) => {
    const code = call.errors[name];
    return code === undefined ? undefined : { type: 'error' as const, message: t(`fieldError.${isFieldError(code) ? code : 'invalid'}`) };
  };
  const field = (name: CallField) => {
    const status = statusOf(name);
    return { htmlName: name, value: call.values[name], onChange: (value: string) => call.set(name, value), ...(status && { status }) };
  };
  const degrees = (name: 'latitude' | 'longitude') => {
    const status = statusOf(name);
    const value = call.values[name];
    return (
      <NumberInput
        label={t(`fieldRules.${name}`)}
        value={value === '' ? null : Number(value)}
        onChange={(next: number | null | undefined) => call.set(name, next?.toString() ?? '')}
        onEntryErrorChange={call.watch(name)}
        step={null}
        hasClear
        {...(status && { status })}
      />
    );
  };
  return (
    <>
      <SettingsGroup title={t('fieldService.caller')} help={t('fieldService.callerHelp')}>
        <Selector
          {...field('channel')}
          label={t('fieldService.channel')}
          options={CALL_CHANNELS.map((value) => ({ value, label: t(`fieldService.sources.${value}`) }))}
        />
        <TextInput {...field('callerName')} label={t('fieldService.callerName')} isRequired />
        <TextInput {...field('callerPhone')} label={t('fieldService.phone')} description={t('fieldService.phoneHelp')} type="tel" />
        <DepartmentPicker
          label={t('fieldService.callerDepartment')}
          value={call.department}
          onChange={call.chooseDepartment}
          status={statusOf('departmentId')}
          isRequired={call.isFromDepartment}
        />
        <TextInput {...field('documentNumber')} label={t('fieldService.documentNumber')} />
      </SettingsGroup>
      <SettingsGroup title={t('fieldService.wayThere')} help={t('fieldService.wayThereHelp')}>
        <TextInput {...field('placeNote')} label={t('fieldService.placeNote')} />
        <HStack gap={3} wrap="wrap">
          {degrees('latitude')}
          {degrees('longitude')}
        </HStack>
      </SettingsGroup>
    </>
  );
}
