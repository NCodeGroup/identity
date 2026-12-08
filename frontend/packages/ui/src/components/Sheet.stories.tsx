import type { Meta, StoryObj } from '@storybook/react-vite';
import { Sheet } from './Sheet.js';

const meta: Meta<typeof Sheet> = {
  title: 'Components/Sheet',
  component: Sheet,
};
export default meta;

type Story = StoryObj<typeof Sheet>;

export const PageData: Story = { args: { children: 'The rows of a page stand on one sheet.' } };
