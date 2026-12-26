import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useEffect, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../api/client';
import { accountKey, profileKey } from '../api/queries';
import type { Account } from '../api/session';
import { chooseLocale, isLocale, openChoice, type Locale } from '../i18n';

/** Changes the language of the page at once. The address and everything that is typed stay. */
export function useChooseLanguage() {
  const { i18n } = useTranslation();
  return (value: string) => {
    if (isLocale(value)) {
      openChoice.set(value);
      void i18n.changeLanguage(value);
    }
  };
}

/** Saves the open choice for the person, one after the other. Until that worked the choice stays open in this tab. */
function useSavedChoice(saved: string | null | undefined, open: Locale | null): Error | null {
  const client = useQueryClient();
  const { mutate, isPending, error, variables } = useMutation({
    mutationFn: (locale: Locale) => unwrap(api.PUT('/api/v1/profile/language', { body: { locale } })),
    onSuccess: (profile, locale) => {
      client.setQueryData(profileKey, profile);
      client.setQueryData<Account | null>(accountKey, (account) => account && { ...account, user: { ...account.user, locale } });
      // The server sorts names by the rules of the language.
      const isOwn = (key: unknown) => key === accountKey[0] || key === profileKey[0];
      void client.invalidateQueries({ predicate: ({ queryKey }) => !isOwn(queryKey[0]) });
    },
  });
  const isRefused = error !== null && variables === open;
  useEffect(() => {
    if (saved === undefined || open === null || isPending || isRefused) {
      return;
    }

    if (open === saved) {
      openChoice.forget();
    } else {
      mutate(open);
    }
  }, [saved, open, isPending, isRefused, mutate]);
  return error;
}

/** Shows the app in the language of the person. Returns why an open choice could not be saved. */
export function useLanguageOf(account: Account | null | undefined): Error | null {
  const { i18n } = useTranslation();
  const open = useSyncExternalStore(openChoice.subscribe, openChoice.read);
  const locale = account && chooseLocale({
    open, saved: account.user.locale, browser: navigator.languages, organization: account.organization.defaultLocale,
  });
  useEffect(() => {
    if (locale) {
      void i18n.changeLanguage(locale);
    }
  }, [i18n, locale]);
  return useSavedChoice(account?.user.locale, open);
}
