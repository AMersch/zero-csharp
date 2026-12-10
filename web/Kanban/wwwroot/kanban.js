// The Kanban board's view: two Lit components. <kanban-board> keeps what the
// C# module last said the board looks like and draws it; every change the
// user makes goes to the module (board.js), and what comes back is drawn
// again. <kanban-card> is one card: it only reports what the user did with
// it, as events.

import { LitElement, html, css } from 'https://cdn.jsdelivr.net/gh/lit/dist@3/core/lit-core.min.js';
import { openBoard } from './board.js';

const headings = { todo: 'To do', doing: 'Doing', done: 'Done' };

class KanbanBoard extends LitElement {
  static properties = { state: { state: true } };

  async connectedCallback() {
    super.connectedCallback();
    this.board ??= await openBoard(this.getAttribute('src') ?? 'Kanban.wasm');
    this.state = this.board.snapshot();
  }

  // The one way the board changes: C# does it, Lit draws the result, and a
  // view transition moves each card from where it was to where it is.
  // Returns the new state.
  //
  // The transition is scoped to the columns (element.startViewTransition):
  // the cards' names are in this shadow root, which a transition of the
  // whole document doesn't see. Browsers without scoped transitions show
  // the change at once. The callback waits for the cards too: Lit draws
  // them after the board.
  change(f) {
    const next = f(this.board);
    const show = async () => {
      this.state = next;
      await this.updateComplete;
      await Promise.all([...this.renderRoot.querySelectorAll('kanban-card')].map(c => c.updateComplete));
    };
    const columns = this.renderRoot.querySelector('.columns');
    if (columns?.startViewTransition) columns.startViewTransition(show).ready.catch(() => {});
    else show();
    return next;
  }

  render() {
    if (!this.state) return html`<p>Loading the board…</p>`;
    const { message, board } = this.state;
    return html`
      <form @submit=${this.add}>
        <input name="title" placeholder="A new card" aria-label="New card's title" autocomplete="off">
        <button>Add</button>
      </form>
      <p class="message" role="status">${message}</p>
      <div class="columns">
        ${board.columns.map((column, c) => html`
          <section class=${column.name} @dragover=${e => e.preventDefault()} @drop=${e => this.drop(e, c)}>
            <h2>${headings[column.name]}
              <span class="count">${column.cards.length}${column.name === 'doing' ? ` of ${board.doingLimit}` : ''}</span>
            </h2>
            ${column.cards.map(card => html`
              <kanban-card .card=${card} .column=${c} style="view-transition-name: card-${card.id}"
                @move=${e => this.change(b => b.move(card.id, e.detail.column, e.detail.position))}
                @rename=${e => this.change(b => b.rename(card.id, e.detail))}
                @remove=${() => this.change(b => b.remove(card.id))}></kanban-card>`)}
          </section>`)}
      </div>`;
  }

  add(e) {
    e.preventDefault();
    const input = e.target.elements.title;
    if (!this.change(b => b.add(input.value)).message) input.value = '';
  }

  // A card dropped on a column goes below the cards whose middle is above
  // the pointer (not counting itself, which leaves its place first).
  drop(e, column) {
    e.preventDefault();
    const id = Number(e.dataTransfer.getData('text/plain'));
    const position = [...e.currentTarget.querySelectorAll('kanban-card')]
      .filter(c => c.card.id !== id)
      .filter(c => { const r = c.getBoundingClientRect(); return r.top + r.height / 2 < e.clientY; })
      .length;
    this.change(b => b.move(id, column, position));
  }

  static styles = css`
    :host { display: block; }
    form { display: flex; gap: .5rem; }
    input { flex: 1; font: inherit; padding: .45rem .6rem; border: 1px solid #c8c3b8; border-radius: 6px; }
    button { font: inherit; padding: .45rem .9rem; border: 0; border-radius: 6px; background: #2f4b3a; color: white; cursor: pointer; }
    .message { min-height: 1.5em; margin: .5rem 0; color: #a33a1f; }
    .columns { display: grid; grid-template-columns: repeat(3, 1fr); gap: 1rem; }
    section { background: #efebe3; border-radius: 10px; padding: .75rem; min-height: 12rem; }
    section.doing { background: #e8eee4; }
    section.done { background: #e6e9ef; }
    h2 { font-size: .95rem; margin: 0 0 .6rem; display: flex; justify-content: space-between; }
    .count { font-weight: normal; color: #6d675c; }
    kanban-card { display: block; margin-bottom: .5rem; }

    /* The cards' transitions (change): each card has a name of its own.
       Only the cards and the columns themselves take part, so * is the
       cards (Chrome 157 doesn't match a view-transition-class here). A
       card only in the new state was added; one only in the old, removed;
       the columns are always in both. */
    ::view-transition { pointer-events: none; }
    ::view-transition-group(*) { animation-duration: .25s; animation-timing-function: ease-in-out; }
    ::view-transition-new(*):only-child { animation: card-in .2s ease-out; }
    ::view-transition-old(*):only-child { animation: card-out .15s ease-in; }
    @keyframes card-in { from { opacity: 0; scale: .92; } }
    @keyframes card-out { to { opacity: 0; scale: .92; } }
    @media (prefers-reduced-motion: reduce) {
      ::view-transition-group(*), ::view-transition-old(*), ::view-transition-new(*) { animation: none !important; }
    }
  `;
}

class KanbanCard extends LitElement {
  static properties = { card: { attribute: false }, column: { type: Number }, editing: { state: true } };

  render() {
    const { id, title } = this.card;
    return html`
      <article draggable="true" @dragstart=${e => e.dataTransfer.setData('text/plain', String(id))}>
        ${this.editing
          ? html`<input .value=${title} aria-label="Card's title" @keydown=${this.key} @blur=${this.save}>`
          : html`<span class="title" title="Double-click to rename" @dblclick=${() => { this.cancelled = false; this.editing = true; }}>${title}</span>`}
        <span class="actions">
          <button aria-label="Move left" ?disabled=${this.column === 0}
            @click=${() => this.send('move', { column: this.column - 1, position: 1e9 })}>‹</button>
          <button aria-label="Move right" ?disabled=${this.column === 2}
            @click=${() => this.send('move', { column: this.column + 1, position: 1e9 })}>›</button>
          <button aria-label="Remove" @click=${() => this.send('remove')}>×</button>
        </span>
      </article>`;
  }

  // Lit reuses a column's card elements when the cards change: an element
  // given another card drops the edit of the one it had (the input's blur,
  // when it goes, must not rename the new card).
  willUpdate(changed) {
    const old = changed.get('card');
    if (this.editing && old && old.id !== this.card.id) {
      this.cancelled = true;
      this.editing = false;
    }
  }

  updated() {
    if (this.editing) this.renderRoot.querySelector('input')?.focus();
  }

  key(e) {
    if (e.key === 'Escape') this.cancelled = true;
    if (e.key === 'Enter' || e.key === 'Escape') e.target.blur();
  }

  save(e) {
    this.editing = false;
    if (!this.cancelled && e.target.value !== this.card.title) this.send('rename', e.target.value);
    this.cancelled = false;
  }

  send(type, detail) {
    this.dispatchEvent(new CustomEvent(type, { detail }));
  }

  static styles = css`
    article { display: flex; align-items: center; gap: .5rem; background: white; border-radius: 8px;
              padding: .55rem .6rem; box-shadow: 0 1px 2px #0002; cursor: grab; }
    .title { flex: 1; overflow-wrap: anywhere; }
    input { flex: 1; font: inherit; padding: .1rem .3rem; }
    .actions { display: flex; gap: .15rem; }
    button { border: 0; background: none; font-size: 1.1rem; line-height: 1; padding: .15rem .35rem;
             border-radius: 4px; cursor: pointer; color: #555; }
    button:hover:not(:disabled) { background: #eee; }
    button:disabled { opacity: .25; cursor: default; }
  `;
}

customElements.define('kanban-board', KanbanBoard);
customElements.define('kanban-card', KanbanCard);
