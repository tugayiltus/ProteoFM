import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Heading } from '@astryxdesign/core/Heading';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { ConditionList } from './ConditionList';
import { STAGES, useRuleVersion } from './fieldRules';

const DIALOG_WIDTH = 560;

/** What a published version asked for. Work keeps the version that it was created with. */
export function VersionDialog({ typeId, number, onClose }: { typeId: string; number: number; onClose: () => void }) {
  const { t } = useTranslation();
  const { data, error } = useRuleVersion(typeId, number);
  return (
    <Dialog isOpen onOpenChange={onClose} width={DIALOG_WIDTH}>
      <Layout
        header={<DialogHeader title={t('fieldRules.version', { number })} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner error={error} />
              {!data && !error && <Spinner label={t('common.loading')} />}
              {data && STAGES.map((stage) => (
                <VStack key={stage} gap={2}>
                  <Heading level={4} accessibilityLevel={3}>{t(`fieldRules.stage.${stage}`)}</Heading>
                  <ConditionList stage={stage} conditions={data.conditions} />
                </VStack>
              ))}
            </VStack>
          </LayoutContent>
        )}
        footer={<LayoutFooter hasDivider><HStack hAlign="end"><Button label={t('common.close')} onClick={onClose} /></HStack></LayoutFooter>}
      />
    </Dialog>
  );
}
