namespace Taskix.Core;

public sealed partial class TaskixService
{
	public Region CreateRegion(string actor, string projectRef, string name, string description = "") =>
		Write(actor, scope =>
		{
			var project = ResolveProject(scope.Sql, projectRef);
			var regionName = Required(name, "Region name");
			if (FindRegion(scope.Sql, project.Id, regionName) is { } existing)
				throw new TaskixException($"{project.Key} already has a region named {existing.Name}.");
			var position = scope.Sql.Scalar("SELECT coalesce(max(position), 0) + 1 FROM regions WHERE project_id = $project", ("$project", project.Id));
			var id = scope.Sql.Scalar(
				"INSERT INTO regions (project_id, name, description, position, created_at) VALUES ($project, $name, $description, $position, $now) RETURNING id",
				("$project", project.Id), ("$name", regionName), ("$description", description.Trim()), ("$position", position), ("$now", scope.Now));
			scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "region", null, regionName);
			return LoadRegion(scope.Sql, id);
		});

	public Region UpdateRegion(string actor, string projectRef, string regionRef, string? name = null, string? description = null, int? position = null) =>
		Write(actor, scope =>
		{
			var project = ResolveProject(scope.Sql, projectRef);
			var region = ResolveRegion(scope.Sql, project, regionRef);
			if (name is not null && Required(name, "Region name") is var newName && newName != region.Name)
			{
				if (FindRegion(scope.Sql, project.Id, newName) is { } other && other.Id != region.Id)
					throw new TaskixException($"{project.Key} already has a region named {other.Name}.");
				scope.Sql.Execute("UPDATE regions SET name = $name WHERE id = $id", ("$name", newName), ("$id", region.Id));
				scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "region", region.Name, newName);
				region = region with { Name = newName };
			}

			if (description is not null && description.Trim() is var newDescription && newDescription != region.Description)
			{
				scope.Sql.Execute("UPDATE regions SET description = $description WHERE id = $id", ("$description", newDescription), ("$id", region.Id));
				scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "region description", null, region.Name);
			}

			if (position is { } target)
				MoveRegion(scope, project, region, target);
			return LoadRegion(scope.Sql, region.Id);
		});

	public void DeleteRegion(string actor, string projectRef, string regionRef) =>
		Write(actor, scope =>
		{
			var project = ResolveProject(scope.Sql, projectRef);
			var region = ResolveRegion(scope.Sql, project, regionRef);
			var members = scope.Sql.Query("SELECT id FROM tasks WHERE region_id = $id", reader => reader.GetInt64(0), ("$id", region.Id));
			foreach (var task in members)
			{
				scope.Sql.Execute("UPDATE tasks SET region_id = NULL WHERE id = $id", ("$id", task));
				scope.Log(project.Id, task, null, ActivityKind.TaskChanged, "region", region.Name);
				Touch(scope, task);
			}

			scope.Sql.Execute("DELETE FROM regions WHERE id = $id", ("$id", region.Id));
			scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "region", region.Name);
			return 0;
		});

	public IReadOnlyList<Region> ListRegions(string projectRef) => Read(sql => Regions(sql, ResolveProject(sql, projectRef).Id));

	private static void MoveRegion(WriteScope scope, Project project, Region region, int target)
	{
		var order = Regions(scope.Sql, project.Id).Select(item => item.Id).ToList();
		var index = Math.Clamp(target, 1, order.Count) - 1;
		if (order.IndexOf(region.Id) == index)
			return;
		order.Remove(region.Id);
		order.Insert(index, region.Id);
		for (var i = 0; i < order.Count; i++)
			scope.Sql.Execute("UPDATE regions SET position = $position WHERE id = $id", ("$position", i + 1), ("$id", order[i]));
		scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "region order", null, region.Name);
	}

	private static long? ResolveRegionId(Sql sql, long projectId, string regionRef)
	{
		if (string.IsNullOrWhiteSpace(regionRef))
			return null;
		return ResolveRegion(sql, LoadProject(sql, projectId), regionRef).Id;
	}

	private static Region ResolveRegion(Sql sql, Project project, string regionRef)
	{
		if (FindRegion(sql, project.Id, regionRef.Trim()) is { } region)
			return region;
		var known = Regions(sql, project.Id);
		throw new TaskixException(known.Count == 0
			? $"{project.Key} has no regions yet."
			: $"{project.Key} has no region '{regionRef.Trim()}'. Regions: {string.Join(", ", known.Select(item => item.Name))}.");
	}

	private static Region? FindRegion(Sql sql, long projectId, string name) =>
		sql.Query($"{RegionSelect} WHERE r.project_id = $project AND r.name = $name COLLATE NOCASE", ReadRegion, ("$project", projectId), ("$name", name)).SingleOrDefault();

	private static Region LoadRegion(Sql sql, long id) => sql.Query($"{RegionSelect} WHERE r.id = $id", ReadRegion, ("$id", id)).Single();

	private static List<Region> Regions(Sql sql, long projectId) =>
		sql.Query($"{RegionSelect} WHERE r.project_id = $project ORDER BY r.position, r.id", ReadRegion, ("$project", projectId));

	private const string RegionSelect = """
		SELECT r.id, r.name, r.description
		FROM regions r
		""";

	private static Region ReadRegion(Microsoft.Data.Sqlite.SqliteDataReader reader) =>
		new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2));
}
