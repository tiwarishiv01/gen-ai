// AgenticAI Frontend Application
class AgenticAIApp {
    constructor() {
        this.selectedAgent = null;
        this.agents = [];
        this.apiBase = '/api/agents';
        this.init();
    }

    async init() {
        this.setupEventListeners();
        await this.loadAgents();
        this.updateAgentCount();
    }

    setupEventListeners() {
        // Create Agent Modal
        document.getElementById('create-agent-btn').addEventListener('click', () => {
            this.showModal('create-agent-modal');
        });

        document.getElementById('create-agent-form').addEventListener('submit', (e) => {
            e.preventDefault();
            this.createAgent();
        });

        // Role suggestions
        document.querySelectorAll('.role-suggestion').forEach(btn => {
            btn.addEventListener('click', () => {
                document.getElementById('agent-role').value = btn.dataset.role;
            });
        });

        // Chat functionality
        document.getElementById('chat-input').addEventListener('keypress', (e) => {
            if (e.key === 'Enter' && !e.shiftKey) {
                e.preventDefault();
                this.sendMessage();
            }
        });

        document.getElementById('send-btn').addEventListener('click', () => {
            this.sendMessage();
        });

        // Memory and goals
        document.getElementById('view-memory-btn').addEventListener('click', () => {
            this.viewAgentMemory();
        });

        document.getElementById('add-goal-btn').addEventListener('click', () => {
            this.showModal('goal-modal');
        });

        document.getElementById('add-goal-form').addEventListener('submit', (e) => {
            e.preventDefault();
            this.addGoal();
        });

        // Modal controls
        document.querySelectorAll('.modal-close').forEach(btn => {
            btn.addEventListener('click', (e) => {
                this.hideModal(e.target.closest('.modal').id);
            });
        });

        document.querySelectorAll('.modal').forEach(modal => {
            modal.addEventListener('click', (e) => {
                if (e.target === modal) {
                    this.hideModal(modal.id);
                }
            });
        });

        // Cancel buttons
        document.getElementById('cancel-create').addEventListener('click', () => {
            this.hideModal('create-agent-modal');
        });

        document.getElementById('cancel-goal').addEventListener('click', () => {
            this.hideModal('goal-modal');
        });
    }

    async loadAgents() {
        try {
            const response = await fetch(this.apiBase);
            if (response.ok) {
                this.agents = await response.json();
                this.renderAgents();
            } else {
                this.showError('Failed to load agents');
            }
        } catch (error) {
            this.showError('Error connecting to server: ' + error.message);
        }
    }

    renderAgents() {
        const agentsList = document.getElementById('agents-list');
        
        if (this.agents.length === 0) {
            agentsList.innerHTML = `
                <div class="empty-state">
                    <i class="fas fa-robot" style="font-size: 2rem; color: var(--text-secondary); margin-bottom: 1rem;"></i>
                    <p style="color: var(--text-secondary); text-align: center;">No agents created yet. Click "Create Agent" to get started!</p>
                </div>
            `;
            return;
        }

        agentsList.innerHTML = this.agents.map(agent => `
            <div class="agent-item ${this.selectedAgent?.id === agent.id ? 'active' : ''}" 
                 onclick="app.selectAgent('${agent.id}')">
                <button class="agent-delete-btn" onclick="event.stopPropagation(); app.deleteAgent('${agent.id}')" title="Delete Agent">
                    <i class="fas fa-times"></i>
                </button>
                <div class="agent-name">${this.escapeHtml(agent.name)}</div>
                <div class="agent-role">${this.escapeHtml(agent.role)}</div>
                <div class="agent-status">
                    <div class="status-dot ${agent.state.toLowerCase()}"></div>
                    <span>${agent.state}</span>
                    <span style="margin-left: auto; font-size: 0.75rem;">
                        ${agent.memoryCount} memories
                    </span>
                </div>
            </div>
        `).join('');
    }

    async selectAgent(agentId) {
        const agent = this.agents.find(a => a.id === agentId);
        if (!agent) return;

        this.selectedAgent = agent;
        this.renderAgents(); // Re-render to show active state
        
        // Update chat header
        document.getElementById('selected-agent-info').innerHTML = `
            <i class="fas fa-robot"></i>
            <div>
                <strong>${this.escapeHtml(agent.name)}</strong>
                <small style="display: block; color: var(--text-secondary);">${this.escapeHtml(agent.role)}</small>
            </div>
        `;

        // Enable chat controls
        document.getElementById('chat-input').disabled = false;
        document.getElementById('send-btn').disabled = false;
        document.getElementById('view-memory-btn').disabled = false;
        document.getElementById('add-goal-btn').disabled = false;
        document.getElementById('chat-input').placeholder = `Chat with ${agent.name}...`;

        // Clear chat and show welcome message for selected agent
        this.clearChat();
        this.addMessage('agent', `Hello! I'm ${agent.name}, your ${agent.role}. How can I help you today?`, new Date());
    }

    async createAgent() {
        const name = document.getElementById('agent-name').value.trim();
        const role = document.getElementById('agent-role').value.trim();

        if (!name || !role) {
            this.showError('Please fill in all fields');
            return;
        }

        // Show simple status message instead of loading screen
        this.showSuccess(`Creating agent "${name}"...`);

        try {
            const response = await fetch(this.apiBase, {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({ name, role })
            });

            if (response.ok) {
                const newAgent = await response.json();
                this.agents.push(newAgent);
                this.renderAgents();
                this.updateAgentCount();
                this.hideModal('create-agent-modal');
                this.clearForm('create-agent-form');
                this.showSuccess(`Welcome ${name}! Your ${role} agent is ready to help.`);
                
                // Auto-select the new agent
                this.selectAgent(newAgent.id);
            } else {
                const error = await response.text();
                this.showError('Failed to create agent: ' + error);
            }
        } catch (error) {
            this.showError('Error creating agent: ' + error.message);
        }
    }

    async sendMessage() {
        if (!this.selectedAgent) return;

        const input = document.getElementById('chat-input');
        const message = input.value.trim();
        
        if (!message) return;

        // Add user message to chat
        this.addMessage('user', message, new Date());
        input.value = '';

        // Show agent thinking
        const thinkingId = this.addMessage('agent', '', new Date(), true);

        this.showLoading(true);

        try {
            const response = await fetch(`${this.apiBase}/${this.selectedAgent.id}/chat`, {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({ message })
            });

            if (response.ok) {
                const result = await response.json();
                
                // Remove thinking indicator and add actual response
                document.getElementById(thinkingId).remove();
                this.addMessage('agent', result.response, new Date(result.timestamp));
            } else {
                document.getElementById(thinkingId).remove();
                this.addMessage('agent', 'Sorry, I encountered an error processing your message.', new Date());
                this.showError('Failed to send message');
            }
        } catch (error) {
            document.getElementById(thinkingId).remove();
            this.addMessage('agent', 'Sorry, I couldn\'t connect to the server.', new Date());
            this.showError('Error sending message: ' + error.message);
        } finally {
            this.showLoading(false);
        }
    }

    addMessage(sender, content, timestamp, isThinking = false) {
        const messagesContainer = document.getElementById('chat-messages');
        const messageId = 'msg-' + Date.now() + '-' + Math.random();
        
        // Remove welcome message if it exists
        const welcomeMessage = messagesContainer.querySelector('.welcome-message');
        if (welcomeMessage) {
            welcomeMessage.remove();
        }

        // Use markdown rendering for agent messages, escape HTML for user messages
        const formattedContent = sender === 'agent' ? this.renderMarkdown(content) : this.escapeHtml(content);

        const messageHtml = `
            <div class="message ${sender}" id="${messageId}">
                <div class="message-avatar">
                    <i class="fas fa-${sender === 'user' ? 'user' : 'robot'}"></i>
                </div>
                <div class="message-content">
                    ${isThinking ? '<div class="agent-thinking"><i class="fas fa-spinner fa-spin"></i> Thinking...</div>' : ''}
                    ${content ? `<div class="message-text">${formattedContent}</div>` : ''}
                    <div class="message-time">${this.formatTime(timestamp)}</div>
                </div>
            </div>
        `;

        messagesContainer.insertAdjacentHTML('beforeend', messageHtml);
        messagesContainer.scrollTop = messagesContainer.scrollHeight;
        
        return messageId;
    }

    clearChat() {
        const messagesContainer = document.getElementById('chat-messages');
        messagesContainer.innerHTML = '';
    }

    async viewAgentMemory() {
        if (!this.selectedAgent) return;

        // Simple status message instead of loading screen
        try {
            const response = await fetch(`${this.apiBase}/${this.selectedAgent.id}/memory?count=20`);
            
            if (response.ok) {
                const memories = await response.json();
                this.renderMemories(memories);
                this.showModal('memory-modal');
            } else {
                this.showError('Failed to load agent memory');
            }
        } catch (error) {
            this.showError('Error loading memory: ' + error.message);
        }
    }

    renderMemories(memories) {
        const memoryContent = document.getElementById('memory-content');
        
        if (memories.length === 0) {
            memoryContent.innerHTML = `
                <div class="empty-state">
                    <i class="fas fa-brain" style="font-size: 2rem; color: var(--text-secondary); margin-bottom: 1rem;"></i>
                    <p style="color: var(--text-secondary); text-align: center;">No memories yet. Start chatting with the agent to build memories!</p>
                </div>
            `;
            return;
        }

        memoryContent.innerHTML = memories.map(memory => `
            <div class="memory-item">
                <div class="memory-header">
                    <span class="memory-type">${memory.type}</span>
                    <span class="memory-importance">Importance: ${(memory.importance * 100).toFixed(0)}%</span>
                </div>
                <div class="memory-text">${this.escapeHtml(memory.content)}</div>
                <div class="memory-meta">
                    ${this.formatTime(new Date(memory.timestamp))} • Accessed ${memory.accessCount} times
                </div>
            </div>
        `).join('');
    }

    async deleteAgent(agentId) {
        const agent = this.agents.find(a => a.id === agentId);
        if (!agent) return;

        // Show custom confirmation dialog
        const confirmed = await this.showConfirm(`Are you sure you want to delete "${agent.name}"? This action cannot be undone.`);
        if (!confirmed) {
            return;
        }

        // Show conversational deletion message
        this.showSuccess(`Saying goodbye to ${agent.name}...`);

        try {
            const response = await fetch(`${this.apiBase}/${agentId}`, {
                method: 'DELETE'
            });

            if (response.ok) {
                // Remove agent from local array
                this.agents = this.agents.filter(a => a.id !== agentId);
                
                // If this was the selected agent, clear selection
                if (this.selectedAgent?.id === agentId) {
                    this.selectedAgent = null;
                    this.clearChat();
                    document.getElementById('selected-agent-info').innerHTML = `
                        <div class="empty-state">
                            <i class="fas fa-robot" style="font-size: 2rem; color: var(--text-secondary); margin-bottom: 1rem;"></i>
                            <p style="color: var(--text-secondary); text-align: center;">Select an agent to start chatting</p>
                        </div>
                    `;
                }
                
                // Update UI
                this.renderAgents();
                this.updateAgentCount();
                this.showSuccess(`${agent.name} has been removed. Thanks for the memories!`);
            } else {
                const error = await response.text();
                this.showError('Failed to delete agent: ' + error);
            }
        } catch (error) {
            this.showError('Error deleting agent: ' + error.message);
        }
    }

    async addGoal() {
        if (!this.selectedAgent) return;

        const goalText = document.getElementById('goal-text').value.trim();
        
        if (!goalText) {
            this.showError('Please enter a goal description');
            return;
        }

        // Show conversational goal message
        this.showSuccess(`Setting up a new goal for ${this.selectedAgent.name}...`);

        try {
            const response = await fetch(`${this.apiBase}/${this.selectedAgent.id}/goals`, {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({ goal: goalText })
            });

            if (response.ok) {
                this.hideModal('goal-modal');
                this.clearForm('add-goal-form');
                this.showSuccess(`Perfect! ${this.selectedAgent.name} is now working on: "${goalText}"`);
                
                // Add a message to chat about the new goal
                this.addMessage('agent', `I've received a new goal: "${goalText}". I'll work on this!`, new Date());
            } else {
                this.showError('Failed to add goal');
            }
        } catch (error) {
            this.showError('Error adding goal: ' + error.message);
        }
    }

    showModal(modalId) {
        document.getElementById(modalId).classList.add('show');
    }

    hideModal(modalId) {
        document.getElementById(modalId).classList.remove('show');
    }

    showConfirm(message) {
        return new Promise((resolve) => {
            const modal = document.getElementById('confirm-modal');
            const messageElement = document.getElementById('confirm-message');
            const confirmBtn = document.getElementById('confirm-ok');
            const cancelBtn = document.getElementById('confirm-cancel');

            messageElement.textContent = message;
            this.showModal('confirm-modal');

            const handleConfirm = () => {
                this.hideModal('confirm-modal');
                confirmBtn.removeEventListener('click', handleConfirm);
                cancelBtn.removeEventListener('click', handleCancel);
                resolve(true);
            };

            const handleCancel = () => {
                this.hideModal('confirm-modal');
                confirmBtn.removeEventListener('click', handleConfirm);
                cancelBtn.removeEventListener('click', handleCancel);
                resolve(false);
            };

            confirmBtn.addEventListener('click', handleConfirm);
            cancelBtn.addEventListener('click', handleCancel);
        });
    }

    showLoading(show) {
        // Instead of showing a loading screen, we'll show conversational messages in the chat
        // This method is kept for compatibility but does minimal work
        if (show) {
            // Optional: Add a subtle loading indicator to the chat input
            const sendBtn = document.getElementById('send-btn');
            if (sendBtn) {
                sendBtn.disabled = true;
                sendBtn.innerHTML = '<i class="fas fa-spinner fa-spin"></i>';
            }
        } else {
            // Re-enable the send button
            const sendBtn = document.getElementById('send-btn');
            if (sendBtn) {
                sendBtn.disabled = false;
                sendBtn.innerHTML = '<i class="fas fa-paper-plane"></i>';
            }
        }
    }

    clearForm(formId) {
        document.getElementById(formId).reset();
    }

    updateAgentCount() {
        document.getElementById('agent-count').textContent = this.agents.length;
    }

    formatTime(date) {
        return date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    }

    escapeHtml(text) {
        const div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }

    renderMarkdown(text) {
        if (!text) return '';
        
        // Basic markdown rendering for agent responses
        let html = this.escapeHtml(text);
        
        // Convert **bold** to <strong>
        html = html.replace(/\*\*(.*?)\*\*/g, '<strong>$1</strong>');
        
        // Convert *italic* to <em>
        html = html.replace(/\*(.*?)\*/g, '<em>$1</em>');
        
        // Convert ## headings to h3
        html = html.replace(/^## (.*$)/gm, '<h3>$1</h3>');
        
        // Convert ### headings to h4
        html = html.replace(/^### (.*$)/gm, '<h4>$1</h4>');
        
        // Convert bullet points
        html = html.replace(/^- (.*$)/gm, '<li>$1</li>');
        
        // Wrap consecutive <li> elements in <ul>
        html = html.replace(/(<li>.*<\/li>(?:\s*<li>.*<\/li>)*)/gm, '<ul>$1</ul>');
        
        // Convert numbered lists
        html = html.replace(/^(\d+)\. (.*$)/gm, '<li>$2</li>');
        
        // Convert line breaks to <br> but preserve paragraph breaks
        html = html.replace(/\n\n/g, '</p><p>');
        html = html.replace(/\n/g, '<br>');
        
        // Wrap in paragraph tags if not already structured
        if (!html.includes('<h') && !html.includes('<ul>') && !html.includes('<ol>')) {
            html = '<p>' + html + '</p>';
        }
        
        return html;
    }

    showError(message) {
        this.showToast(message, 'error');
    }

    showSuccess(message) {
        this.showToast(message, 'success');
    }

    showToast(message, type = 'info') {
        // Create toast element
        const toast = document.createElement('div');
        toast.style.cssText = `
            position: fixed;
            top: 20px;
            right: 20px;
            background: ${type === 'error' ? 'var(--error-color)' : type === 'success' ? 'var(--success-color)' : 'var(--primary-color)'};
            color: white;
            padding: 1rem 1.5rem;
            border-radius: 0.5rem;
            box-shadow: var(--shadow-lg);
            z-index: 3000;
            max-width: 400px;
            opacity: 0;
            transform: translateX(100%);
            transition: all 0.3s ease;
        `;
        
        toast.innerHTML = `
            <div style="display: flex; align-items: center; gap: 0.5rem;">
                <i class="fas fa-${type === 'error' ? 'exclamation-circle' : type === 'success' ? 'check-circle' : 'info-circle'}"></i>
                <span>${this.escapeHtml(message)}</span>
            </div>
        `;

        document.body.appendChild(toast);

        // Animate in
        setTimeout(() => {
            toast.style.opacity = '1';
            toast.style.transform = 'translateX(0)';
        }, 10);

        // Animate out and remove
        setTimeout(() => {
            toast.style.opacity = '0';
            toast.style.transform = 'translateX(100%)';
            setTimeout(() => {
                if (toast.parentNode) {
                    toast.parentNode.removeChild(toast);
                }
            }, 300);
        }, 3000);
    }
}

// Initialize the application when the page loads
let app;
document.addEventListener('DOMContentLoaded', () => {
    app = new AgenticAIApp();
});
