import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { useTranslation } from 'react-i18next';

interface Props {
  name: string;
  isActive: boolean;
  /** What can be done with an active record. */
  items: { label: string; onClick: () => void }[];
  onActivate: () => void;
  onDeactivate: () => void;
}

/** The actions of a row. An inactive record can only be activated. */
export function RowMenu({ name, isActive, items, onActivate, onDeactivate }: Props) {
  const { t } = useTranslation();
  return (
    <MoreMenu
      label={t('people.actionsFor', { name })}
      items={isActive ? [...items, { label: t('locations.deactivate'), onClick: onDeactivate }] : [{ label: t('locations.activate'), onClick: onActivate }]}
    />
  );
}
