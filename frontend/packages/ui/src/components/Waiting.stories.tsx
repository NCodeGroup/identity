import type { Meta, StoryObj } from '@storybook/react-vite';
import { Waiting } from './Waiting.js';

const meta: Meta<typeof Waiting> = {
  title: 'Components/Waiting',
  component: Waiting,
};
export default meta;

type Story = StoryObj<typeof Waiting>;

export const LoadingClients: Story = { args: { children: 'Loading clients' } };
export const Counting: Story = { args: { children: 'Signing 2 of 5' } };
