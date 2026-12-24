import type { ComponentPropsWithRef } from 'react';
import { Link } from 'react-router';

type Props = ComponentPropsWithRef<'a'> & { to?: unknown };

/** Pages of the app open without a page load. The API and other sites are left to the browser. */
export function AppLink({ href = '', to: _sameAsHref, children, ...rest }: Props) {
  const isPage = href.startsWith('/') && !href.startsWith('/api/');
  return isPage ? <Link to={href} {...rest}>{children}</Link> : <a href={href} {...rest}>{children}</a>;
}
