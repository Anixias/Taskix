using System.Collections.ObjectModel;

namespace Taskix.App.ViewModels;

internal static class CollectionSync
{
	public static void Sync<TItem, TSource>(
		ObservableCollection<TItem> target,
		IReadOnlyList<TSource> source,
		Func<TItem, TSource, bool> matches,
		Func<TSource, TItem> create,
		Func<TItem, TSource, TItem> update)
	{
		for (var i = 0; i < source.Count; i++)
		{
			var found = -1;
			for (var j = i; j < target.Count; j++)
			{
				if (!matches(target[j], source[i]))
					continue;
				found = j;
				break;
			}

			if (found < 0)
			{
				target.Insert(i, create(source[i]));
				continue;
			}

			if (found != i)
				target.Move(found, i);
			var updated = update(target[i], source[i]);
			if (!ReferenceEquals(updated, target[i]))
				target[i] = updated;
		}

		while (target.Count > source.Count)
			target.RemoveAt(target.Count - 1);
	}
}
