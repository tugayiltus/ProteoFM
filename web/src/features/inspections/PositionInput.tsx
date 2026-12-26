import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAnswer, type Answer } from '../procedures/answers';
import type { Field } from '../procedures/definition';
import { useAnswerText } from './useAnswerText';

const LONGEST_WAIT_MS = 30_000;
/** The codes of `GeolocationPositionError`. */
const DENIED = 1;
const TIMEOUT = 3;

type Trouble = 'denied' | 'timeout' | 'unavailable';

const troubleOf = (code: number): Trouble => {
  if (code === DENIED) {
    return 'denied';
  }

  return code === TIMEOUT ? 'timeout' : 'unavailable';
};

/** Takes the position of the device, and only when the person asks for it. Whoever cannot or does not want to give it says so with a reason. */
export function PositionInput({ field, answer, onAnswer }: { field: Field; answer: Answer | undefined; onAnswer: (answer: Answer | null) => void }) {
  const { t } = useTranslation();
  const write = useAnswerText();
  const [isReading, setIsReading] = useState(false);
  const [trouble, setTrouble] = useState<Trouble | null>(null);
  const place = isAnswer(answer, 'place') ? answer : null;
  const take = () => {
    // Without a safe connection the browser has no such service.
    if (!('geolocation' in navigator)) {
      setTrouble('unavailable');
      return;
    }

    setIsReading(true);
    setTrouble(null);
    navigator.geolocation.getCurrentPosition(({ coords: { latitude, longitude, accuracy } }) => {
      setIsReading(false);
      onAnswer({ type: 'place', fieldId: field.id, latitude, longitude, accuracyMeters: accuracy });
    }, ({ code }) => {
      setIsReading(false);
      setTrouble(troubleOf(code));
    }, { enableHighAccuracy: true, timeout: LONGEST_WAIT_MS, maximumAge: 0 });
  };
  return (
    <VStack gap={2}>
      <Text type="supporting" color="secondary">{t('inspections.position.help')}</Text>
      {place && <Text>{write(field, place)}</Text>}
      {trouble && <Banner status="warning" container="card" title={t(`inspections.position.${trouble}`)} />}
      <HStack gap={2} wrap="wrap">
        <Button label={t(place ? 'inspections.position.again' : 'inspections.position.take')} isLoading={isReading} onClick={take} />
        {place && <Button label={t('inspections.position.remove')} variant="ghost" onClick={() => onAnswer(null)} />}
      </HStack>
    </VStack>
  );
}
