import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { DeviceError } from './devices';

/** Says why the camera or the microphone gave nothing. It never looks like a success. */
export function DeviceProblemBanner({ device, error }: { device: 'camera' | 'microphone'; error: unknown }) {
  const { t } = useTranslation();
  return error instanceof DeviceError
    ? <Banner role="alert" status="warning" container="card" title={t(`fieldRules.device.${device}.${error.reason}`)} />
    : <ProblemBanner error={error} />;
}
