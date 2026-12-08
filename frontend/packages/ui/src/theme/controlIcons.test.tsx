import { describe, expect, it } from 'vitest';
import { render } from '@testing-library/react';
import {
  CONTROL_FACE,
  CONTROL_MARK,
  CheckboxCheckedIcon,
  CheckboxIcon,
  CheckboxIndeterminateIcon,
  RadioCheckedIcon,
  RadioIcon,
} from './controlIcons.js';

describe('the control icons', () => {
  it.each([
    ['CheckboxIcon', CheckboxIcon, 'NcCheckboxIcon', 0],
    ['CheckboxCheckedIcon', CheckboxCheckedIcon, 'NcCheckboxCheckedIcon', 1],
    ['CheckboxIndeterminateIcon', CheckboxIndeterminateIcon, 'NcCheckboxIndeterminateIcon', 1],
    ['RadioIcon', RadioIcon, 'NcRadioIcon', 0],
    ['RadioCheckedIcon', RadioCheckedIcon, 'NcRadioCheckedIcon', 1],
  ] as const)('draws %s as one face and its marks', (_name, Icon, testId, marks) => {
    const { getByTestId } = render(<Icon />);
    const svg = getByTestId(testId);

    expect(svg.querySelectorAll(`.${CONTROL_FACE}`)).toHaveLength(1);
    expect(svg.querySelectorAll(`.${CONTROL_MARK}`)).toHaveLength(marks);
  });

  it('draws a check box face as a square and a radio face as a circle', () => {
    const box = render(<CheckboxIcon />).container.querySelector(`.${CONTROL_FACE}`);
    const radio = render(<RadioIcon />).container.querySelector(`.${CONTROL_FACE}`);

    expect(box?.tagName).toBe('rect');
    expect(radio?.tagName).toBe('circle');
  });
});
