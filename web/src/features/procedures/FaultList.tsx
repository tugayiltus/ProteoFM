import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { Definition } from './definition';
import { placeOfFault, type ProcedureFault } from './faults';

interface Props {
  definition: Definition;
  faults: ProcedureFault[];
  isUnsaved: boolean;
  onChoose: (sectionId: string | null, fieldId: string | null) => void;
}

/** Everything that keeps the draft from being published. Each entry leads to its place. */
export function FaultList({ definition, faults, isUnsaved, onChoose }: Props) {
  const { t } = useTranslation();
  if (faults.length === 0) {
    return null;
  }

  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('procedures.faultsTitle', { count: faults.length })}</Heading>
      <Text type="supporting" color="secondary">{t(isUnsaved ? 'procedures.faultsOld' : 'procedures.faultsHelp')}</Text>
      <List aria-label={t('procedures.faultsList')} hasDividers>
        {faults.map((fault) => {
          const { section, field } = placeOfFault(definition, fault);
          const name = field
            ? field.label.trim() || t('procedures.unnamedField')
            : section && (section.title.trim() || t('procedures.unnamedSection'));
          return (
            <ListItem
              key={`${fault.kind} ${fault.sectionId} ${fault.fieldId}`}
              label={name ?? t('procedures.wholeForm')}
              description={t(`procedures.faults.${fault.kind}`)}
              {...(section && { onClick: () => onChoose(section.id, field?.id ?? null) })}
            />
          );
        })}
      </List>
    </VStack>
  );
}
