using System.Collections.ObjectModel;

namespace DotBoxD.Queryable.Ast;

// Marks values owned by the query model. A public ReadOnlyCollection can wrap a
// mutable list, so its type alone is not sufficient for a prepared lookup.
internal sealed class QueryValueSnapshot(QueryValue[] values) : ReadOnlyCollection<QueryValue>(values);
