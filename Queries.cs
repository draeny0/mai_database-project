static class Queries
{
    public static int Offset(int? page) => (Math.Clamp(page ?? 1,1,1000000)-1)*10;

    public static List<Dictionary<string,object?>> List(Db db,string entity,string? q,string? filter,string? sort,int? page)
    {
        var (source,search,group,extra) = entity switch
        {
            "clients" => ("""
                SELECT
                    c.*,
                    d.number,
                    d.issued_on,
                    (SELECT count(*) FROM holders h WHERE h.client_id = c.id) AS accounts
                FROM clients c
                JOIN documents d ON c.id = d.client_id
                ""","concat_ws(' ', id, full_name, phone, number)","''","full_name"),
            "accounts" => ("SELECT * FROM account_list","concat_ws(' ', id, full_name, branch)","status","amount DESC"),
            "cards" => ("""
                SELECT k.*, c.full_name
                FROM cards k
                JOIN clients c ON c.id = k.client_id
                ""","concat_ws(' ', id, account_id, full_name)","status","daily_limit DESC"),
            "operations" => ("SELECT * FROM journal","concat_ws(' ', id, src, dst, memo)","kind","amount DESC"),
            _ => throw new ArgumentException("Нет такой коллекции")
        };
        var order = sort switch
        {
            "extra" => extra+", id DESC", "first" => "id ASC",
            _ => entity=="operations" ? "booked_at DESC,id DESC" : "id DESC"
        };
        return db.Rows($"""
            SELECT *
            FROM ({source}) t
            WHERE (@p0 = '' OR strpos(lower({search}), lower(@p0)) > 0)
                AND (@p1 = '' OR {group} = @p1)
            ORDER BY {order}
            LIMIT 11 OFFSET @p2
            """,q?.Trim() ?? "",filter ?? "",Offset(page));
    }
}
