import { Heading } from '@astryxdesign/core/Heading';
import { useEffect, useRef } from 'react';
import { NavigationType, useLocation, useNavigationType } from 'react-router';
import { PRODUCT_NAME } from './brand';

/** The key that the router gives to the address with which the app was opened. */
const FIRST_PAGE = 'default';

/**
 * The title of a page. After a move inside the app it takes the focus, so that a screen reader reads it.
 * A filter only rewrites the address of the open page. The person is still typing then, and the focus stays.
 */
export function PageHeading({ title, language }: { title: string; language?: string | undefined }) {
  const heading = useRef<HTMLHeadingElement>(null);
  const { key, pathname } = useLocation();
  const isRewritten = useNavigationType() === NavigationType.Replace;
  const shown = useRef('');
  useEffect(() => {
    const isSamePage = isRewritten && shown.current === pathname;
    shown.current = pathname;
    if (key !== FIRST_PAGE && !isSamePage) {
      heading.current?.focus();
    }
  }, [key, pathname, isRewritten]);
  return (
    <>
      <title>{`${title} · ${PRODUCT_NAME}`}</title>
      <Heading level={1} ref={heading} tabIndex={-1}><span lang={language}>{title}</span></Heading>
    </>
  );
}
