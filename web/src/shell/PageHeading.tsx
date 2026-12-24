import { Heading } from '@astryxdesign/core/Heading';
import { useEffect, useRef } from 'react';
import { useLocation } from 'react-router';

/** The key that the router gives to the address with which the app was opened. */
const FIRST_PAGE = 'default';

/** The title of a page. After a move inside the app it takes the focus, so that a screen reader reads it. */
export function PageHeading({ title }: { title: string }) {
  const heading = useRef<HTMLHeadingElement>(null);
  const { key } = useLocation();
  useEffect(() => {
    if (key !== FIRST_PAGE) {
      heading.current?.focus();
    }
  }, [key]);
  return (
    <>
      <title>{`${title} · ProteoFM`}</title>
      <Heading level={1} ref={heading} tabIndex={-1}>{title}</Heading>
    </>
  );
}
