import { Button } from '@astryxdesign/core/Button';
import { Center } from '@astryxdesign/core/Center';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { Navigate, Outlet, useLocation } from 'react-router';
import { useAccount } from '../api/session';
import { AppFrame } from './AppFrame';
import { ClosedPage } from './ErrorPages';
import { ProblemBanner } from './ProblemBanner';
import { VendorFrame } from './VendorFrame';
import { isClosedPage } from './closedPages';
import { useLanguageOf } from './useLanguage';
import { isVendorAddress, VENDOR_HOME } from './vendorAddresses';

/** Lets only a signed-in person through, in the language of that person. */
export function SignedIn() {
  const { t } = useTranslation();
  const { pathname, search } = useLocation();
  const { data: account, error, refetch, isFetching } = useAccount();
  const languageError = useLanguageOf(account);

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

  // A person of a vendor stays outside: every other address leads to the own jobs.
  if (account.vendorId !== null) {
    return isVendorAddress(pathname)
      ? <VendorFrame account={account} languageError={languageError}><Outlet context={account} /></VendorFrame>
      : <Navigate replace to={VENDOR_HOME} />;
  }

  return (
    <AppFrame account={account} languageError={languageError}>
      {isClosedPage(account, pathname) ? <ClosedPage /> : <Outlet context={account} />}
    </AppFrame>
  );
}
