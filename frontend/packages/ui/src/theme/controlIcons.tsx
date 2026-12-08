import { createSvgIcon } from '@mui/material/utils';

/** The class of a check box's or a radio's face, which the theme fills and edges. */
export const CONTROL_FACE = 'NcControl-face';

/** The class of a check box's tick or bar and of a chosen radio's dot, which the theme inks. */
export const CONTROL_MARK = 'NcControl-mark';

/** An unchecked check box: its face alone. */
export const CheckboxIcon = createSvgIcon(
  <rect className={CONTROL_FACE} x="3.5" y="3.5" width="17" height="17" rx="3.5" />,
  'NcCheckbox',
);

/** A checked check box: its face and a tick. */
export const CheckboxCheckedIcon = createSvgIcon(
  [
    <rect key="face" className={CONTROL_FACE} x="3.5" y="3.5" width="17" height="17" rx="3.5" />,
    <path key="mark" className={CONTROL_MARK} d="M7.5 12.5l3 3 6-6.5" />,
  ],
  'NcCheckboxChecked',
);

/** A check box neither checked nor unchecked: its face and a bar. */
export const CheckboxIndeterminateIcon = createSvgIcon(
  [
    <rect key="face" className={CONTROL_FACE} x="3.5" y="3.5" width="17" height="17" rx="3.5" />,
    <path key="mark" className={CONTROL_MARK} d="M8 12h8" />,
  ],
  'NcCheckboxIndeterminate',
);

/** A radio not chosen: its face alone. */
export const RadioIcon = createSvgIcon(
  <circle className={CONTROL_FACE} cx="12" cy="12" r="8.5" />,
  'NcRadio',
);

/** A chosen radio: its face, which the theme rings, and a dot. */
export const RadioCheckedIcon = createSvgIcon(
  [
    <circle key="face" className={CONTROL_FACE} cx="12" cy="12" r="8" />,
    <circle key="mark" className={CONTROL_MARK} cx="12" cy="12" r="4" />,
  ],
  'NcRadioChecked',
);
