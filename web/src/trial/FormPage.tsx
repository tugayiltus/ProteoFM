import { Button } from '@astryxdesign/core/Button';
import { DateInput } from '@astryxdesign/core/DateInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import type { ISODateString } from '@astryxdesign/core/utils';
import { Done } from '../shell/Done';
import { Page } from '../shell/Page';
import { useDates } from '../shell/useDates';
import { useForm } from '../shell/useForm';

const isDay = (text: string): text is ISODateString => /^\d{4}-\d{2}-\d{2}$/.test(text);

/** Only for development and tests: a form with a day, which belongs to no time zone. */
export default function FormPage() {
  const { day } = useDates();
  const form = useForm({ initial: { title: '', due: '' }, required: ['title', 'due'], submit: () => Promise.resolve() });
  const { value, onChange, htmlName: _name, ...due } = form.field('due');
  return (
    <Page title="Trial form">
      <form {...form.formProps}>
        <VStack gap={4}>
          {form.isDone && <Done text={`${form.values.title}: ${day(form.values.due)}`} />}
          <TextInput {...form.field('title')} label="Title" />
          <DateInput
            {...due}
            label="Due date"
            {...(isDay(value) && { value })}
            onChange={(chosen) => onChange(chosen ?? '')}
          />
          <HStack><Button label="Send" type="submit" variant="primary" isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </Page>
  );
}
