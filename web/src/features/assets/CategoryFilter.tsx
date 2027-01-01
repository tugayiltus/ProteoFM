import { useState } from 'react';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import type { CategoryItem } from '../categories/categories';
import { CategoryPicker } from './CategoryPicker';
import { useCategory } from './assets';

/**
 * Narrows a list to one category. The address knows only the id, and the server tells the name a moment later.
 * So the field keeps the category that was chosen here: without it nothing would be there that could take the focus.
 */
export function CategoryFilter({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const id = address.id('category');
  const [chosen, setChosen] = useState<CategoryItem | null>(null);
  const isChosenHere = chosen?.id === id;
  const { data } = useCategory(isChosenHere ? null : id);
  return (
    <CategoryPicker
      value={isChosenHere ? chosen : data ?? null}
      onChange={(category) => {
        setChosen(category);
        address.choose('category', category?.id ?? null);
      }}
      isFilter
    />
  );
}
