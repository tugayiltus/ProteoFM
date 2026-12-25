/** Some browsers read the content only after the click has returned. */
const READING_MS = 60_000;

/** Lets the browser store a file that the page has received. */
export function saveFile(content: Blob, name: string) {
  const address = URL.createObjectURL(content);
  const link = document.createElement('a');
  link.href = address;
  link.download = name;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(address), READING_MS);
}
