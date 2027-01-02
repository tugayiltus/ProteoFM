import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { useTranslation } from 'react-i18next';
import { useNarrowScreen } from './useNarrowScreen';

interface MoreAction {
  label: string;
  href?: string;
  onClick?: () => void;
  isDisabled?: boolean;
  /** An address that is a step of the work, and not only a way to another page. */
  isButton?: boolean;
  /** It takes something away. */
  isDestructive?: boolean;
}

/** An action that this person or this record does not have stands as `false`. */
type Actions = readonly (MoreAction | false)[];
const NO_ACTIONS: Actions = [];

interface Props {
  /** What stands in the header as long as there is room. */
  items?: Actions;
  /** What always stands in the menu. */
  menu?: Actions;
}

/** Everything in the header beside the main button. On a narrow screen it is one menu, so that the content starts on the first screen. */
export function MoreActions({ items = NO_ACTIONS, menu = NO_ACTIONS }: Props) {
  const { t } = useTranslation();
  const isNarrow = useNarrowScreen();
  const shown = items.filter((item) => item !== false);
  const hidden = menu.filter((item) => item !== false);
  // A menu with a single entry would only add a step.
  const isFolded = isNarrow && shown.length + hidden.length > 1;
  const entries = (isFolded ? [...shown, ...hidden] : hidden).map(({ label, href, onClick, isDisabled, isDestructive }) => ({
    label, ...(href && { href }), ...(onClick && { onClick }), ...(isDisabled && { isDisabled }),
    ...(isDestructive && { variant: 'destructive' as const }),
  }));
  return (
    <>
      {!isFolded && shown.map(({ label, href, onClick, isDisabled = false, isButton = false, isDestructive = false }) => (
        href && !isButton
          ? <Link key={label} href={href}>{label}</Link>
          : (
            <Button
              key={label}
              label={label}
              isDisabled={isDisabled}
              {...(isDestructive && { variant: 'destructive' as const })}
              {...(href && { href })}
              {...(onClick && { onClick })}
            />
          )
      ))}
      {entries.length > 0 && <MoreMenu label={t('common.moreActions')} items={entries} />}
    </>
  );
}
