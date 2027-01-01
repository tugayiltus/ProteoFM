import { createContext } from 'react';

/** Whether a group stands in the columns of a record. Then the column sets its width. */
export const StackedGroups = createContext(false);

/** How much of the screen, in pixels, the menu and the facts take from the content beside them. 0 where the content has the page to itself. */
export const TakenWidth = createContext(0);
