import { Collapsible } from '@astryxdesign/core/Collapsible';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ListSearch } from './ListSearch';
import type { useAddressFilter } from './useAddressFilter';

/** Up to here the filters would fill the first screen, so they stand behind one button. */
const NARROW_SCREEN = '(max-width: 40rem)';
const SEARCH_WIDTH = 320;

interface Props {
  address: ReturnType<typeof useAddressFilter>;
  /** Without it the list cannot be searched by words. */
  searchLabel?: string | undefined;
  /** The filters that stand beside the search. */
  children?: ReactNode;
  /** What stands below them, such as the filters that a person needs less often. */
  more?: ReactNode;
}

/** The search and the filters of a list. On a narrow screen only the search stands open, and the button counts the filters that are set. */
export function ListFilters({ address, searchLabel, children, more }: Props) {
  const { t } = useTranslation();
  const isNarrow = useMediaQuery(NARROW_SCREEN);
  const [isOpen, setIsOpen] = useState(false);
  const search = searchLabel && (
    <ListSearch
      label={searchLabel}
      value={address.search}
      onChange={(text) => address.change('search', text)}
      {...(!isNarrow && { width: SEARCH_WIDTH })}
    />
  );
  const hasFilters = Boolean(children) || Boolean(more);
  if (!isNarrow) {
    return (
      <VStack gap={3}>
        <HStack gap={3} wrap="wrap" vAlign="end">{search}{children}</HStack>
        {more}
      </VStack>
    );
  }

  return (
    <VStack gap={3}>
      {search}
      {hasFilters && (
        <Collapsible
          trigger={address.filterCount > 0 ? t('common.filtersSet', { number: address.filterCount }) : t('common.filters')}
          isOpen={isOpen}
          onOpenChange={setIsOpen}
        >
          {isOpen && (
            <VStack gap={3}>
              <HStack gap={3} wrap="wrap" vAlign="end">{children}</HStack>
              {more}
            </VStack>
          )}
        </Collapsible>
      )}
    </VStack>
  );
}
