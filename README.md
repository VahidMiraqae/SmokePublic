# Smoke MCP Server

A Model Context Protocol (MCP) server providing tools for Notes, Todos, Messages, Turns, and Automation workflows.

## Features

### 📝 Notes
- Create notes with title and content
- List all notes
- Get specific note by ID
- Update existing notes
- Delete notes

### ✅ Todos
- Create todo items with priority and due dates
- List all todos
- Mark todos as complete
- Delete todos

### 💬 Messages
- Send messages to channels
- List messages from specific channels
- Support for message priorities (low, normal, urgent)

### 🔄 Turns
- Create conversation turns with roles (user, assistant, system)
- Retrieve all turns in a conversation

### ⚡ Automation (Workflow)
- Create automation workflows with triggers and actions
- List all workflows
- Execute workflows by ID

## Installation

```bash
npm install
```

## Usage

Start the MCP server:

```bash
npm start
```

The server runs on stdio and can be connected to any MCP-compatible client.

## Data Storage

All data is stored in JSON files in the `mcp-data/` directory:
- `notes.json` - Notes storage
- `todos.json` - Todos storage
- `messages.json` - Messages storage
- `turns.json` - Conversation turns storage
- `automation.json` - Workflow automation storage

## Available Tools

### Notes Tools
- `create_note(title, content)` - Create a new note
- `list_notes()` - List all notes
- `get_note(id)` - Get a specific note
- `update_note(id, title?, content?)` - Update a note
- `delete_note(id)` - Delete a note

### Todos Tools
- `create_todo(title, description?, priority?, dueDate?)` - Create a todo
- `list_todos()` - List all todos
- `complete_todo(id)` - Mark todo as complete
- `delete_todo(id)` - Delete a todo

### Messages Tools
- `send_message(channel, content, priority?)` - Send a message
- `list_messages(channel, limit?)` - List messages in a channel

### Turns Tools
- `create_turn(conversationId, content, role)` - Create a conversation turn
- `get_turns(conversationId)` - Get all turns in a conversation

### Automation Tools
- `create_workflow(name, trigger, actions)` - Create a workflow
- `list_workflows()` - List all workflows
- `execute_workflow(id)` - Execute a workflow

## Example Integration

Connect this MCP server to your application using the MCP SDK:

```javascript
import { Client } from '@modelcontextprotocol/sdk/client/index.js';
import { StdioClientTransport } from '@modelcontextprotocol/sdk/client/stdio.js';

const client = new Client({
  name: 'my-app',
  version: '1.0.0'
});

const transport = new StdioClientTransport({
  command: 'node',
  args: ['mcp-server.js']
});

await client.connect(transport);

// Use the tools
const result = await client.callTool({
  name: 'create_note',
  arguments: {
    title: 'My Note',
    content: 'This is my note content'
  }
});
```
