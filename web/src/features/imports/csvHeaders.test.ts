import { expect, test } from 'vitest';
import { columnsOf, errorsAfter, missingFields } from './columns';
import { readHeaders } from './csvHeaders';

const bytes = (text: string) => new TextEncoder().encode(text).buffer;
const read = (text: string) => readHeaders(bytes(text));

test.each([
  ['code,name,type\r\nA,B,C', ['code', 'name', 'type']],
  ['code;name\nA;1,5', ['code', 'name']],
  ['\uFEFF"code","name"\r\n', ['code', 'name']],
  ['"Code, short"; name \n', ['Code, short', 'name']],
  ['"with ""quotes""",name', ['with "quotes"', 'name']],
  ['"two\nlines",name\nA,B', ['two\nlines', 'name']],
  ['code,,\nA,,', ['code', '', '']],
  ['code', ['code']],
])('the headers of %j are read', (text, expected) => {
  // A comma inside of quotes is a part of the header, so only the semicolon counts there.
  expect(read(text)).toEqual(expected);
});

test.each([
  ['', 'import.empty'],
  [' \r\n', 'import.empty'],
  ['code,name;type\n', 'import.separator'],
  ['co"de,name\n', 'import.format'],
  ['"code"x,name\n', 'import.format'],
  ['"code,name\nA,B', 'import.format'],
  ['code\0,name', 'import.encoding'],
  [Array.from({ length: 257 }, (_, index) => `c${index}`).join(','), 'import.too_many_columns'],
])('the headers of %j are refused with the code of the server', (text, code) => {
  expect(() => read(text)).toThrow(expect.objectContaining({ code }));
});

test('a file in another encoding is refused', () => {
  expect(() => readHeaders(new Uint8Array([0x63, 0xf6, 0x64, 0x65]).buffer)).toThrow(expect.objectContaining({ code: 'import.encoding' }));
});

const FIELDS = ['code', 'name', 'parentCode'];
const fieldsOf = (columns: ReturnType<typeof columnsOf>) => columns.map(({ header, field }) => [header, field]);

test('a known header stands for its field, and every other one waits for a choice', () => {
  expect(fieldsOf(columnsOf(['CODE', 'Label', '__proto__'], FIELDS, new Map(), {}))).toEqual([
    ['CODE', 'code'], ['Label', undefined], ['__proto__', undefined],
  ]);
  expect(fieldsOf(columnsOf(['code', 'Label'], FIELDS, new Map([['code', null], ['Label', 'name']]), {}))).toEqual([['code', null], ['Label', 'name']]);
});

test('an empty column is shown only after the server has named it', () => {
  const headers = ['code', '', ''];
  expect(columnsOf(headers, FIELDS, new Map(), {})).toHaveLength(1);
  expect(columnsOf(headers, FIELDS, new Map(), { 'columns.3': ['required'] })[1]).toEqual({ header: '', numbers: [2, 3], field: undefined, error: 'required' });
  expect(columnsOf(headers, FIELDS, new Map([['', null]]), {})[1]).toMatchObject({ header: '', field: null });
});

test('a choice settles the error of its column and of duplicates, and the others stay', () => {
  const errors = {
    'columns.1': ['import.column_unknown'], 'columns.2': ['import.column_unknown'], 'columns.3': ['import.column_duplicate'], 'fields.name': ['required'],
  };
  const [first] = columnsOf(['a', 'b', 'c'], FIELDS, new Map(), errors);
  expect(first).toBeDefined();
  expect(first && errorsAfter(errors, first)).toEqual({ 'columns.2': ['import.column_unknown'], 'fields.name': ['required'] });
});

test('a missing field is told until a column stands for it', () => {
  const errors = { 'fields.name': ['required'], 'fields.code': ['required'], 'columns.1': ['import.column_unknown'] };
  expect(missingFields(errors, columnsOf(['code', 'Label'], FIELDS, new Map(), errors))).toEqual(['name']);
  expect(missingFields(errors, columnsOf(['code', 'Label'], FIELDS, new Map([['Label', 'name']]), errors))).toEqual([]);
});
