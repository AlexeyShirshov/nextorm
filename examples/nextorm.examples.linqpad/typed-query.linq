<Query Kind="Statements">
</Query>

var filtered = Authors
    .Where(a => a.Id > 1)
    .OrderBy(a => a.Id)
    .Select(a => new { a.Id, a.Name })
    .ToList();
("FILTERED:" + string.Join(",", filtered.Select(r => r.Id + "=" + r.Name))).Dump();

var joined = Books
    .Join(Authors, (b, a) => b.AuthorId == a.Id)
    .Where(p => p.Item1.Year != null)
    .OrderBy(p => p.Item1.Id)
    .Select(p => new { Title = p.Item1.Title, AuthorName = p.Item2.Name, p.Item1.Year })
    .ToList();
("JOINED:" + string.Join(",", joined.Select(r => r.Title + "=" + r.AuthorName + "=" + r.Year))).Dump();
joined.Dump();
