import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDebounced } from '../../shell/useDebounced';
import { languageOf, readyFormAddress, useSuggestions } from './gallery';

/**
 * Ready forms that fit the title while it is typed. They take neither the focus nor the text: a form opens in a tab of its own,
 * and a screen reader hears only how many there are.
 */
export function Suggestions({ title }: { title: string }) {
  const { t, i18n } = useTranslation();
  const language = languageOf(null, i18n.language);
  const { forms, total, error } = useSuggestions(useDebounced(title), language);
  const found = [
    t('procedures.suggestions', { count: total }),
    ...(total > forms.length ? [t('procedures.suggestionsShown', { number: forms.length })] : []),
  ].join(' ');
  return (
    <VStack gap={1}>
      <Text type="supporting" color="secondary" role="status">
        {error ? t('procedures.noSuggestions') : forms.length > 0 && found}
      </Text>
      {!error && forms.length > 0 && (
        <List aria-label={t('procedures.readyForms')} density="compact">
          {forms.map((form) => (
            <ListItem
              key={form.code}
              label={<Link href={readyFormAddress(form.code, language)} isExternalLink>{form.title}</Link>}
              description={<Text type="supporting">{`${form.code} · ${form.subSector.name}`}</Text>}
            />
          ))}
        </List>
      )}
    </VStack>
  );
}
