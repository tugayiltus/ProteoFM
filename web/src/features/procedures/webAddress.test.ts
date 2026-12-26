import { expect, test } from 'vitest';
import { FORM } from '../../../test/procedures';
import { isWebAddress, plainAddress, withPlainAddresses } from './webAddress';

test.each([
  ['https://münchen.test/größe?q=ı', 'https://xn--mnchen-3ya.test/gr%C3%B6%C3%9Fe?q=%C4%B1'],
  ['https://north.test', 'https://north.test/'],
  ['https://north.test/a?folder=c:\\pumps\\new#part\\one', 'https://north.test/a?folder=c:%5Cpumps%5Cnew#part%5Cone'],
  ['  https://north.test/a b ', 'https://north.test/a%20b'],
])('%s is saved as %s', (typed, saved) => {
  expect(plainAddress(typed)).toBe(saved);
});

test.each(['north.test', 'http://münchen.test/', 'mailto:ada@north.test', 'javascript:alert(1)', 'https://', ''])('%s stays as it was typed', (typed) => {
  expect(plainAddress(typed)).toBe(typed);
  expect(isWebAddress(typed)).toBe(false);
});

test('only the web addresses of a draft are changed', () => {
  const [first, ...others] = FORM.sections;
  const [field, ...rest] = first?.fields ?? [];
  if (!first || !field) {
    throw new Error('The form of the tests has a first field');
  }

  const withAddress = (webAddress: string) => ({ ...FORM, sections: [{ ...first, fields: [{ ...field, webAddress }, ...rest] }, ...others] });
  expect(withPlainAddresses(withAddress('https://north.test/ä'))).toEqual(withAddress('https://north.test/%C3%A4'));
  expect(withPlainAddresses(FORM)).toEqual(FORM);
});
