import {
  BoltIcon, BuildingOffice2Icon, ComputerDesktopIcon, FireIcon, InboxStackIcon, KeyIcon, LifebuoyIcon, ShieldCheckIcon, SparklesIcon, TruckIcon,
  UserIcon, WrenchScrewdriverIcon,
} from '@heroicons/react/24/outline';

/** The icons that a service or a category can choose, by the name that the server keeps. */
export const ICONS = {
  repair: WrenchScrewdriverIcon,
  computer: ComputerDesktopIcon,
  power: BoltIcon,
  heating: FireIcon,
  building: BuildingOffice2Icon,
  cleaning: SparklesIcon,
  transport: TruckIcon,
  access: KeyIcon,
  safety: ShieldCheckIcon,
  person: UserIcon,
  help: LifebuoyIcon,
} as const;
export type IconName = keyof typeof ICONS;

export const isIconName = (name: string): name is IconName => Object.hasOwn(ICONS, name);

/** The picture of a service. A name that this client does not know gets the common one. */
export const iconOf = (name: string | null) => (name && isIconName(name) ? ICONS[name] : InboxStackIcon);
