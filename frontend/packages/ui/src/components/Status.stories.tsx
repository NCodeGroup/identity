import type { Meta, StoryObj } from '@storybook/react-vite';
import { Status } from './Status.js';

const meta: Meta<typeof Status> = {
  title: 'Components/Status',
  component: Status,
};
export default meta;

type Story = StoryObj<typeof Status>;

export const Success: Story = { args: { kind: 'success', children: 'Active' } };
export const Warning: Story = { args: { kind: 'warning', children: 'Expired' } };
export const Danger: Story = { args: { kind: 'danger', children: '3 failed' } };
export const Info: Story = { args: { kind: 'info', children: 'Partial' } };
export const Off: Story = { args: { kind: 'off', children: 'Disabled' } };
