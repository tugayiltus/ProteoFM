import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { DraftFault } from './draftFaults';
import type { FormDefinition } from './form';

/** The section and the field of a fault, as far as they are still in the draft. */
function placeOf({ sections }: FormDefinition, { sectionId, fieldId }: DraftFault) {
  const section = sections.find(({ id, fields }) => (fieldId ? fields.some((field) => field.id === fieldId) : id === sectionId));
  return { section, field: section?.fields.find(({ id }) => id === fieldId) };
}

interface ListProps {
  definition: FormDefinition;
  faults: DraftFault[];
  isUnsaved: boolean;
  onChoose: (sectionId: string, fieldId: string | null) => void;
}

/** Everything that is wrong with the saved draft. Each entry leads to its place. */
export function FaultList({ definition, faults, isUnsaved, onChoose }: ListProps) {
  const { t } = useTranslation();
  if (faults.length === 0) {
    return null;
  }

  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('requestCatalog.faultsTitle', { count: faults.length })}</Heading>
      <Text type="supporting" color="secondary">{t(isUnsaved ? 'requestCatalog.faultsOld' : 'requestCatalog.faultsHelp')}</Text>
      <List aria-label={t('requestCatalog.faultsList')} hasDividers>
        {faults.map((fault) => {
          const { section, field } = placeOf(definition, fault);
          const nameOf = () => {
            if (field) {
              return field.label.trim() || t('requestCatalog.unnamedField');
            }

            if (section && !fault.fieldId) {
              return section.title.trim() || t('requestCatalog.unnamedSection');
            }

            // The faults come from the last save, and their place can be gone since then.
            return t(fault.fieldId || fault.sectionId ? 'requestCatalog.removedPlace' : 'requestCatalog.wholeForm');
          };
          return (
            <ListItem
              key={`${fault.kind} ${fault.sectionId} ${fault.fieldId}`}
              label={nameOf()}
              description={<Text type="supporting">{t(`requestCatalog.faults.${fault.kind}`)}</Text>}
              {...(section && { onClick: () => onChoose(section.id, field?.id ?? null) })}
            />
          );
        })}
      </List>
    </VStack>
  );
}

/** What the check has found at one section or one field. */
export function FaultNote({ faults }: { faults: DraftFault[] }) {
  const { t } = useTranslation();
  const texts = [...new Set(faults.map(({ kind }) => t(`requestCatalog.faults.${kind}`)))];
  return texts.length > 0 ? <Banner status="warning" container="card" title={texts.join(' ')} /> : null;
}
