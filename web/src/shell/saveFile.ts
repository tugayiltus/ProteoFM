/** The browser reads the file after the click, so the address lives a little longer. */
const ADDRESS_LIFE_MS = 60_000;

/** Hands a file to the browser, which saves it the way the person has set it up. */
export function saveFile(file: Blob, name: string) {
  const address = URL.createObjectURL(file);
  const link = document.createElement('a');
  link.href = address;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(address), ADDRESS_LIFE_MS);
}
