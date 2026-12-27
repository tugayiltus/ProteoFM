import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { sendOnce } from '../../api/sendOnce';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { problemText } from '../../shell/problemText';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { limited } from '../procedures/textLimits';
import { fieldsOf, languageName, LONGEST, type TranslationItem } from './translations';

/** The narrowest column, in pixels. On a phone the translation stands under its original. */
const COLUMN_WIDTH = 240;
const CHANGED_TERMS = 'translation.changed_terms';
const SOURCE_CHANGED = 'translation.source_changed';

const serverName = (name: string) => `texts.${name}`;
const isStale = (error: unknown) => isConflict(error) || (error instanceof ApiError && error.code === SOURCE_CHANGED);

interface Props {
  item: TranslationItem;
  /** It does not wait any more: somebody has approved it, or its original has changed. */
  isGone: boolean;
  onApproved: () => void;
  onReload: () => void;
  onClose: () => void;
}

/** The original beside its translation. What the person typed stays, also when the translation does not wait any more. */
export function ReviewForm({ item, isGone, onApproved, onReload, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const heading = useRef<HTMLHeadingElement>(null);
  const names = Object.keys(item.original);
  const corrected = (values: Record<string, string>) => names.filter((name) => values[name] !== item.texts?.[name]);
  const form = useForm<string>({
    initial: Object.fromEntries(names.map((name) => [name, item.texts?.[name] ?? ''])),
    required: names,
    serverNames: Object.fromEntries(names.map((name) => [name, serverName(name)])),
    submit: async (values) => {
      const { translationId, version, sourceVersion } = item;
      if (!translationId || version === null) {
        throw new Error('This translation cannot be approved.');
      }

      const changed = corrected(values);
      const body = { version, sourceVersion, texts: changed.length > 0 ? values : null };
      try {
        await sendOnce(['approve translation', orgId, translationId, body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/translations/{translationId}/approve', {
            params: { path: { orgId, translationId } }, body, headers,
          }))
        ));
      } catch (error) {
        // The server does not name the field. The texts of the machine have passed its check, so only a corrected one can be wrong.
        throw error instanceof ApiError && error.code === CHANGED_TERMS
          ? new ApiError(error.status, error.code, Object.fromEntries(changed.map((name) => [serverName(name), [error.code]])))
          : error;
      }

      onApproved();
    },
  });

  const reload = () => {
    form.reset();
    onReload();
  };
  // The input has no property for its language, and a screen reader needs it.
  const inLanguage = (input: HTMLTextAreaElement | null) => input?.setAttribute('lang', item.language);
  useEffect(() => heading.current?.focus(), []);
  const typed = corrected(form.values);
  // An old translation must not stay on the screen. Only what the person wrote does.
  const shown = fieldsOf(item.original).filter(({ name }) => !isGone || typed.includes(name));
  return (
    <Card>
      <form {...form.formProps}>
        <UnsavedChanges isUnsaved={form.isUnsaved} />
        <VStack gap={4}>
          <Heading level={2} ref={heading} tabIndex={-1}>
            {t('translations.check', { kind: t(`translations.kind.${item.kind}`), language: languageName(t, item.language) })}
          </Heading>
          {isGone
            ? <Banner role="alert" status="warning" container="card" title={t(typed.length > 0 ? 'translations.goneTyped' : 'translations.gone')} />
            : (
              <>
                {item.code && <Banner status="info" container="card" title={problemText(t, item.code)} description={t('translations.writeIt')} />}
                <ProblemBanner
                  error={form.error}
                  endContent={isStale(form.error) ? <Button label={t('common.reload')} onClick={reload} /> : undefined}
                />
                <Unconfirmed error={form.error} />
              </>
            )}
          {shown.map(({ name, field, number }) => {
            const label = field ? t(`translations.field.${field}`) : t('translations.option', { number });
            return (
              <Grid key={name} columns={{ minWidth: COLUMN_WIDTH, max: 2 }} gap={4} align="start">
                {!isGone && (
                  <VStack gap={1}>
                    <Text type="label">{t('translations.originalOf', { field: label, language: languageName(t, item.sourceLanguage) })}</Text>
                    <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}><span lang={item.sourceLanguage}>{item.original[name]}</span></Text>
                  </VStack>
                )}
                <TextArea {...limited(form.field(name), LONGEST.text)} label={label} isReadOnly={isGone} ref={inLanguage} />
              </Grid>
            );
          })}
          <HStack gap={2} wrap="wrap">
            {!isGone && <Button label={t('translations.approve')} type="submit" variant="primary" isLoading={form.isPending} />}
            <Button label={t(isGone ? 'common.close' : 'common.cancel')} variant="ghost" isDisabled={form.isPending} onClick={onClose} />
          </HStack>
        </VStack>
      </form>
    </Card>
  );
}
