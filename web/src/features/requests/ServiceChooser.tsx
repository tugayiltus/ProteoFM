import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState, type Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { ListSearch } from '../../shell/ListSearch';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDebounced } from '../../shell/useDebounced';
import { placeName } from '../assets/assets';
import { iconOf } from '../requestCatalog/icons';
import { inTreeOrder, withBelow } from '../requestCatalog/tree';
import { useCatalog, type CatalogService } from './catalog';

interface Props {
  facilityId: string;
  /** Where the focus goes when the person is led to the choice. */
  heading: Ref<HTMLHeadingElement>;
  isDisabled: boolean;
  onChoose: (service: CatalogService) => void;
  onWithoutService: () => void;
}

/** The services of a facility that the person can ask for, by category or by a word. */
export function ServiceChooser({ facilityId, heading, isDisabled, onChoose, onWithoutService }: Props) {
  const { t } = useTranslation();
  const [search, setSearch] = useState('');
  const [chosenId, setChosenId] = useState<string | null>(null);
  const { data, error } = useCatalog(facilityId, useDebounced(search.trim()));
  const placed = inTreeOrder(data?.categories ?? []);
  // At another facility the category may be missing.
  const categoryId = placed.some(({ category }) => category.id === chosenId) ? chosenId : null;
  const wanted = data && categoryId ? withBelow(data.categories, categoryId) : null;
  const services = (data?.services ?? []).filter((service) => !wanted || wanted.has(service.categoryId));
  const names = new Map(placed.map(({ category, path }) => [category.id, placeName([...path, category.name])]));
  return (
    <SettingsGroup headingRef={heading} title={t('requests.service')} help={t('requests.serviceHelp')}>
      <HStack gap={3} wrap="wrap" vAlign="end">
        <ListSearch label={t('requests.findService')} value={search} onChange={setSearch} />
        <Selector
          label={t('requests.category')}
          placeholder={t('approvals.anyCategory')}
          value={categoryId}
          options={placed.map(({ category, path }) => ({ value: category.id, label: placeName([...path, category.name]) }))}
          onChange={setChosenId}
          hasClear
          hasSearch
        />
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && services.length === 0 && <Text role="status">{t('requests.noService')}</Text>}
      {services.length > 0 && (
        <List aria-label={t('requests.services')} hasDividers>
          {services.map((service) => (
            <ListItem
              key={service.id}
              label={service.title}
              description={(
                <VStack gap={1}>
                  {service.description && <Text type="supporting">{service.description}</Text>}
                  <Text type="supporting" color="secondary">{names.get(service.categoryId)}</Text>
                </VStack>
              )}
              startContent={<Icon icon={iconOf(service.icon)} />}
              onClick={() => onChoose(service)}
              isDisabled={isDisabled}
            />
          ))}
        </List>
      )}
      <HStack><Button label={t('requests.withoutService')} variant="ghost" onClick={onWithoutService} /></HStack>
    </SettingsGroup>
  );
}
