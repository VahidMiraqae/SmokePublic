import { Server } from '@modelcontextprotocol/sdk/server/index.js';
import { StdioServerTransport } from '@modelcontextprotocol/sdk/server/stdio.js';
import { CallToolRequestSchema, ListToolsRequestSchema } from '@modelcontextprotocol/sdk/types.js';
import fs from 'fs/promises';
import path from 'path';

const DATA_DIR = './mcp-data';
const NOTES_FILE = path.join(DATA_DIR, 'notes.json');
const TODOS_FILE = path.join(DATA_DIR, 'todos.json');
const MESSAGES_FILE = path.join(DATA_DIR, 'messages.json');
const TURNS_FILE = path.join(DATA_DIR, 'turns.json');
const AUTOMATION_FILE = path.join(DATA_DIR, 'automation.json');

// Ensure data directory exists
async function ensureDataDir() {
  try {
    await fs.mkdir(DATA_DIR, { recursive: true });
  } catch (err) {
    console.error('Error creating data directory:', err);
  }
}

// Load data from file
async function loadData(filePath) {
  try {
    const data = await fs.readFile(filePath, 'utf-8');
    return JSON.parse(data);
  } catch (err) {
    if (err.code === 'ENOENT') {
      return [];
    }
    console.error(`Error loading ${filePath}:`, err);
    return [];
  }
}

// Save data to file
async function saveData(filePath, data) {
  try {
    await fs.writeFile(filePath, JSON.stringify(data, null, 2), 'utf-8');
  } catch (err) {
    console.error(`Error saving ${filePath}:`, err);
  }
}

// Generate unique ID
function generateId() {
  return Date.now().toString(36) + Math.random().toString(36).substr(2);
}

const server = new Server(
  {
    name: 'smoke-mcp-server',
    version: '1.0.0',
  },
  {
    capabilities: {
      tools: {},
    },
  }
);

// List available tools
server.setRequestHandler(ListToolsRequestSchema, async () => {
  return {
    tools: [
      // Notes tools
      {
        name: 'create_note',
        description: 'Create a new note with title and content',
        inputSchema: {
          type: 'object',
          properties: {
            title: { type: 'string', description: 'Note title' },
            content: { type: 'string', description: 'Note content' },
          },
          required: ['title', 'content'],
        },
      },
      {
        name: 'list_notes',
        description: 'List all notes',
        inputSchema: {
          type: 'object',
          properties: {},
        },
      },
      {
        name: 'get_note',
        description: 'Get a specific note by ID',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string', description: 'Note ID' },
          },
          required: ['id'],
        },
      },
      {
        name: 'update_note',
        description: 'Update a note by ID',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string', description: 'Note ID' },
            title: { type: 'string', description: 'New title' },
            content: { type: 'string', description: 'New content' },
          },
          required: ['id'],
        },
      },
      {
        name: 'delete_note',
        description: 'Delete a note by ID',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string', description: 'Note ID' },
          },
          required: ['id'],
        },
      },

      // Todos tools
      {
        name: 'create_todo',
        description: 'Create a new todo item',
        inputSchema: {
          type: 'object',
          properties: {
            title: { type: 'string', description: 'Todo title' },
            description: { type: 'string', description: 'Todo description' },
            priority: { type: 'string', enum: ['low', 'medium', 'high'], description: 'Priority level' },
            dueDate: { type: 'string', description: 'Due date (ISO format)' },
          },
          required: ['title'],
        },
      },
      {
        name: 'list_todos',
        description: 'List all todos',
        inputSchema: {
          type: 'object',
          properties: {},
        },
      },
      {
        name: 'complete_todo',
        description: 'Mark a todo as complete',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string', description: 'Todo ID' },
          },
          required: ['id'],
        },
      },
      {
        name: 'delete_todo',
        description: 'Delete a todo by ID',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string', description: 'Todo ID' },
          },
          required: ['id'],
        },
      },

      // Messages tools
      {
        name: 'send_message',
        description: 'Send a message to a channel or user',
        inputSchema: {
          type: 'object',
          properties: {
            channel: { type: 'string', description: 'Channel name' },
            content: { type: 'string', description: 'Message content' },
            priority: { type: 'string', enum: ['low', 'normal', 'urgent'], description: 'Message priority' },
          },
          required: ['channel', 'content'],
        },
      },
      {
        name: 'list_messages',
        description: 'List messages in a channel',
        inputSchema: {
          type: 'object',
          properties: {
            channel: { type: 'string', description: 'Channel name' },
            limit: { type: 'number', description: 'Number of messages to retrieve' },
          },
          required: ['channel'],
        },
      },

      // Turns tools
      {
        name: 'create_turn',
        description: 'Create a new turn in a conversation or workflow',
        inputSchema: {
          type: 'object',
          properties: {
            conversationId: { type: 'string', description: 'Conversation ID' },
            content: { type: 'string', description: 'Turn content' },
            role: { type: 'string', enum: ['user', 'assistant', 'system'], description: 'Role of the turn' },
          },
          required: ['conversationId', 'content', 'role'],
        },
      },
      {
        name: 'get_turns',
        description: 'Get all turns in a conversation',
        inputSchema: {
          type: 'object',
          properties: {
            conversationId: { type: 'string', description: 'Conversation ID' },
          },
          required: ['conversationId'],
        },
      },

      // Automation tools
      {
        name: 'create_workflow',
        description: 'Create a new automation workflow',
        inputSchema: {
          type: 'object',
          properties: {
            name: { type: 'string', description: 'Workflow name' },
            trigger: { type: 'string', description: 'Trigger condition' },
            actions: { type: 'array', items: { type: 'string' }, description: 'List of actions' },
          },
          required: ['name', 'trigger', 'actions'],
        },
      },
      {
        name: 'list_workflows',
        description: 'List all automation workflows',
        inputSchema: {
          type: 'object',
          properties: {},
        },
      },
      {
        name: 'execute_workflow',
        description: 'Execute a workflow by ID',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string', description: 'Workflow ID' },
          },
          required: ['id'],
        },
      },
    ],
  };
});

// Handle tool calls
server.setRequestHandler(CallToolRequestSchema, async (request) => {
  const { name, arguments: args } = request.params;

  await ensureDataDir();

  try {
    switch (name) {
      // Notes handlers
      case 'create_note': {
        const notes = await loadData(NOTES_FILE);
        const note = {
          id: generateId(),
          title: args.title,
          content: args.content,
          createdAt: new Date().toISOString(),
          updatedAt: new Date().toISOString(),
        };
        notes.push(note);
        await saveData(NOTES_FILE, notes);
        return {
          content: [{ type: 'text', text: `Note created with ID: ${note.id}` }],
        };
      }

      case 'list_notes': {
        const notes = await loadData(NOTES_FILE);
        return {
          content: [{ type: 'text', text: JSON.stringify(notes, null, 2) }],
        };
      }

      case 'get_note': {
        const notes = await loadData(NOTES_FILE);
        const note = notes.find((n) => n.id === args.id);
        if (!note) {
          throw new Error('Note not found');
        }
        return {
          content: [{ type: 'text', text: JSON.stringify(note, null, 2) }],
        };
      }

      case 'update_note': {
        const notes = await loadData(NOTES_FILE);
        const index = notes.findIndex((n) => n.id === args.id);
        if (index === -1) {
          throw new Error('Note not found');
        }
        notes[index] = {
          ...notes[index],
          title: args.title || notes[index].title,
          content: args.content || notes[index].content,
          updatedAt: new Date().toISOString(),
        };
        await saveData(NOTES_FILE, notes);
        return {
          content: [{ type: 'text', text: 'Note updated successfully' }],
        };
      }

      case 'delete_note': {
        const notes = await loadData(NOTES_FILE);
        const filtered = notes.filter((n) => n.id !== args.id);
        if (filtered.length === notes.length) {
          throw new Error('Note not found');
        }
        await saveData(NOTES_FILE, filtered);
        return {
          content: [{ type: 'text', text: 'Note deleted successfully' }],
        };
      }

      // Todos handlers
      case 'create_todo': {
        const todos = await loadData(TODOS_FILE);
        const todo = {
          id: generateId(),
          title: args.title,
          description: args.description || '',
          priority: args.priority || 'medium',
          dueDate: args.dueDate || null,
          completed: false,
          createdAt: new Date().toISOString(),
        };
        todos.push(todo);
        await saveData(TODOS_FILE, todos);
        return {
          content: [{ type: 'text', text: `Todo created with ID: ${todo.id}` }],
        };
      }

      case 'list_todos': {
        const todos = await loadData(TODOS_FILE);
        return {
          content: [{ type: 'text', text: JSON.stringify(todos, null, 2) }],
        };
      }

      case 'complete_todo': {
        const todos = await loadData(TODOS_FILE);
        const todo = todos.find((t) => t.id === args.id);
        if (!todo) {
          throw new Error('Todo not found');
        }
        todo.completed = true;
        todo.completedAt = new Date().toISOString();
        await saveData(TODOS_FILE, todos);
        return {
          content: [{ type: 'text', text: 'Todo marked as complete' }],
        };
      }

      case 'delete_todo': {
        const todos = await loadData(TODOS_FILE);
        const filtered = todos.filter((t) => t.id !== args.id);
        if (filtered.length === todos.length) {
          throw new Error('Todo not found');
        }
        await saveData(TODOS_FILE, filtered);
        return {
          content: [{ type: 'text', text: 'Todo deleted successfully' }],
        };
      }

      // Messages handlers
      case 'send_message': {
        const messages = await loadData(MESSAGES_FILE);
        const message = {
          id: generateId(),
          channel: args.channel,
          content: args.content,
          priority: args.priority || 'normal',
          timestamp: new Date().toISOString(),
        };
        messages.push(message);
        await saveData(MESSAGES_FILE, messages);
        return {
          content: [{ type: 'text', text: `Message sent with ID: ${message.id}` }],
        };
      }

      case 'list_messages': {
        const messages = await loadData(MESSAGES_FILE);
        const channelMessages = messages.filter((m) => m.channel === args.channel);
        const limit = args.limit || 50;
        const recentMessages = channelMessages.slice(-limit);
        return {
          content: [{ type: 'text', text: JSON.stringify(recentMessages, null, 2) }],
        };
      }

      // Turns handlers
      case 'create_turn': {
        const turns = await loadData(TURNS_FILE);
        const turn = {
          id: generateId(),
          conversationId: args.conversationId,
          content: args.content,
          role: args.role,
          timestamp: new Date().toISOString(),
        };
        turns.push(turn);
        await saveData(TURNS_FILE, turns);
        return {
          content: [{ type: 'text', text: `Turn created with ID: ${turn.id}` }],
        };
      }

      case 'get_turns': {
        const turns = await loadData(TURNS_FILE);
        const conversationTurns = turns.filter((t) => t.conversationId === args.conversationId);
        return {
          content: [{ type: 'text', text: JSON.stringify(conversationTurns, null, 2) }],
        };
      }

      // Automation handlers
      case 'create_workflow': {
        const workflows = await loadData(AUTOMATION_FILE);
        const workflow = {
          id: generateId(),
          name: args.name,
          trigger: args.trigger,
          actions: args.actions,
          enabled: true,
          createdAt: new Date().toISOString(),
        };
        workflows.push(workflow);
        await saveData(AUTOMATION_FILE, workflows);
        return {
          content: [{ type: 'text', text: `Workflow created with ID: ${workflow.id}` }],
        };
      }

      case 'list_workflows': {
        const workflows = await loadData(AUTOMATION_FILE);
        return {
          content: [{ type: 'text', text: JSON.stringify(workflows, null, 2) }],
        };
      }

      case 'execute_workflow': {
        const workflows = await loadData(AUTOMATION_FILE);
        const workflow = workflows.find((w) => w.id === args.id);
        if (!workflow) {
          throw new Error('Workflow not found');
        }
        
        // Simulate workflow execution
        const results = workflow.actions.map((action, index) => ({
          step: index + 1,
          action,
          status: 'completed',
          timestamp: new Date().toISOString(),
        }));

        return {
          content: [{ type: 'text', text: JSON.stringify(results, null, 2) }],
        };
      }

      default:
        throw new Error(`Unknown tool: ${name}`);
    }
  } catch (error) {
    return {
      content: [{ type: 'text', text: `Error: ${error.message}` }],
      isError: true,
    };
  }
});

// Start the server
async function main() {
  const transport = new StdioServerTransport();
  await server.connect(transport);
  console.error('Smoke MCP Server running on stdio');
}

main().catch((error) => {
  console.error('Fatal error:', error);
  process.exit(1);
});
