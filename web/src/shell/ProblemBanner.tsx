import { Banner } from '@astryxdesign/core/Banner';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';
import { problemText } from './problemText';

/** Tells at once why something did not work. */
export function ProblemBanner({ error, endContent }: { error: unknown; endContent?: ReactNode }) {
  const { t } = useTranslation();
  if (!error) {
    return null;
  }

  const sentences = [problemText(t, error instanceof ApiError ? error.code : 'unknown')];
  if (error instanceof ApiError && error.retryAfter !== undefined) {
    sentences.push(t('error.wait', { count: error.retryAfter }));
  }

  return <Banner role="alert" status="error" container="card" title={sentences.join(' ')} endContent={endContent} />;
}
