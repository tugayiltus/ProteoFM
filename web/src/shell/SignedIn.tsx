import { Button } from '@astryxdesign/core/Button';
import { Center } from '@astryxdesign/core/Center';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate, Outlet, useLocation } from 'react-router';
import { useAccount } from '../api/session';
import { chooseLocale } from '../i18n';
import { AppFrame } from './AppFrame';
import { ProblemBanner } from './ProblemBanner';

/** Lets only a signed-in person through, in the language of that person. */
export function SignedIn() {
  const { t, i18n } = useTranslation();
  const { pathname, search } = useLocation();
  const { data: account, error, refetch, isFetching } = useAccount();
  const locale = account && chooseLocale([account.user.locale ?? account.organization.defaultLocale]);
  useEffect(() => {
    if (locale) {
      void i18n.changeLanguage(locale);
    }
  }, [i18n, locale]);

  if (account === null) {
    const wanted = pathname + search;
    return <Navigate replace to={wanted === '/' ? '/sign-in' : `/sign-in?next=${encodeURIComponent(wanted)}`} />;
  }

  if (account === undefined) {
    return (
      <Center role="main" axis="both" padding={4} minHeight="100dvh">
        {error
          ? (
            <ProblemBanner
              error={error}
              endContent={<Button label={t('common.retry')} isLoading={isFetching} onClick={() => void refetch()} />}
            />
          )
          : <Spinner label={t('common.loading')} />}
      </Center>
    );
  }

  return <AppFrame account={account}><Outlet context={account} /></AppFrame>;
}
