/** Reads the name that the server gives a file. */
export const fileNameOf = (response: Response | undefined, fallback: string) =>
  /filename="?([^";]+)/.exec(response?.headers.get('Content-Disposition') ?? '')?.[1] ?? fallback;
