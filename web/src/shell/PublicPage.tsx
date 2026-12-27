import { AppShell } from '@astryxdesign/core/AppShell';
import { Card } from '@astryxdesign/core/Card';
import { Center } from '@astryxdesign/core/Center';
import { Icon } from '@astryxdesign/core/Icon';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { BuildingOffice2Icon } from '@heroicons/react/24/outline';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { LOCALES } from '../i18n';
import { PageHeading } from './PageHeading';
import { PRODUCT_NAME } from './brand';
import { useChooseLanguage } from './useLanguage';

const CARD_WIDTH = 400;

function LanguageChoice() {
  const { t, i18n } = useTranslation();
  const choose = useChooseLanguage();
  return (
    <Selector
      label={t('language.label')}
      options={LOCALES.map((value) => ({ value, label: t(`language.${value}`) }))}
      value={i18n.language}
      onChange={choose}
    />
  );
}

/** The frame of a page that needs no session. */
export function PublicPage({ title, intro, width = CARD_WIDTH, children }: {
  title: string;
  intro?: string;
  /** The widest that the page gets, in pixels. A page to read takes more than a form. */
  width?: number;
  children: ReactNode;
}) {
  return (
    <AppShell height="auto" mobileNav={false}>
      <Center axis="both" padding={4} minHeight="100dvh">
        <VStack gap={4} hAlign="stretch" width="100%" maxWidth={width}>
          <VStack gap={2} hAlign="center">
            <Icon icon={BuildingOffice2Icon} size="lg" />
            <Text type="body" weight="bold" size="lg">{PRODUCT_NAME}</Text>
          </VStack>
          <Card padding={6} width="100%">
            <VStack gap={4} hAlign="stretch">
              <VStack gap={1}>
                <PageHeading title={title} />
                {intro && <Text type="body" color="secondary">{intro}</Text>}
              </VStack>
              {children}
            </VStack>
          </Card>
          <LanguageChoice />
        </VStack>
      </Center>
    </AppShell>
  );
}
