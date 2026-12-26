import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { useQueryClient, type Query } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';
import { isPassing } from '../api/queries';
import { problemText } from './problemText';

interface Props {
  error: unknown;
  endContent?: ReactNode;
  /** Sentences for single codes, where the usual one does not fit the place. */
  texts?: Readonly<Record<string, string>>;
}

/** Tells at once why something did not work. What could not be read because of a passing failure can be read again. */
export function ProblemBanner({ error, endContent, texts }: Props) {
  const { t } = useTranslation();
  const client = useQueryClient();
  if (!error) {
    return null;
  }

  const code = error instanceof ApiError ? error.code : 'unknown';
  const sentences = [texts?.[code] ?? problemText(t, code)];
  if (error instanceof ApiError && error.retryAfter !== undefined) {
    sentences.push(t('error.wait', { count: error.retryAfter }));
  }

  // Only a query is asked again. A change is sent again with its own button.
  const failed = { predicate: (query: Query) => query.state.error === error };
  const canRetry = isPassing(error) && client.getQueryCache().findAll(failed).length > 0;
  const retry = <Button label={t('common.retry')} onClick={() => void client.refetchQueries(failed)} />;
  return (
    <Banner
      role="alert"
      status="error"
      container="card"
      title={sentences.join(' ')}
      endContent={endContent ?? (canRetry && retry)}
    />
  );
}
