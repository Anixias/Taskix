namespace Taskix.Mcp;

internal static class Instructions
{
	public const string Text = """
		Taskix is the shared task board and memory for the user's projects. Several agents and sessions work on the same projects; Taskix is how work, findings and decisions outlive any one session. Use it as you work, not only at the end.

		- Start of work in a project: call `brief` with the project key, or with your working directory if you do not know the key. If no project matches, ask the user before creating one with `create_project` (register the repository folder as one of its paths).
		- Tasks under "Sent back" in the brief are ones the user reviewed and returned, with their comment quoted. Handle them before other work: claim the task, address the comment, then `submit_for_review` again.
		- Before investigating anything, `search` for what is already known about it.
		- Before starting a task, `claim_task` it; claims tell other agents who is working on what. Claiming a backlog or ready task moves it to in_progress. Never take over another agent's claim unless the user asks you to.
		- Projects can have regions: named lanes for larger features (`brief` lists them). Put new tasks in the region they belong to, move tasks between regions with `update_task`, and create a region with `create_region` when a new feature area starts.
		- Pass `session`, a link to your own session, when you claim a task and when you submit it, so the user can open the session that owns the task. In the Claude app, get it from `get_session` with "self" (its `link`); skip it where no such link exists.
		- Before building, write the task's design with `update_task` (`design`): what will be built and how, the invariants it keeps, what it deliberately leaves out. The user reviews against it.
		- When the work is done, call `submit_for_review` with a summary written for the reviewer: what changed (files and behavior), how it was verified, and anything left open. It moves the task to review and releases your claim. A task the user sends back returns to ready with their comment in its timeline; read it before continuing.
		- Record what you learn as you go with `add_entry`: `finding` for facts you established (causes, measurements, how something works), `decision` for choices made and why, `question` for things only the user can decide, `note` for progress. Attach entries to the task they belong to, or to the project for knowledge that outlives any one task.
		- Write every entry for a future agent with no context: name the files, symbols, commands and results, and say what is still unknown.
		- Keep status current: in_progress while working, blocked with an entry saying why, review (through `submit_for_review`) when it needs the user's check. Only the user moves reviewed work to done. `release_task` a task you stop working on without finishing it.
		- Create tasks for follow-up work you discover instead of leaving it in your reply, and link related tasks.
		- When a finding turns out wrong, `retract_entry` it with the reason and record the correct one.
		- Answer a question entry by adding an entry with `replyTo` set to it.
		""";
}
