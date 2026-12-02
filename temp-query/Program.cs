using Npgsql;
var conn = new NpgsqlConnection(args[0]);
conn.Open();
var cmd = new NpgsqlCommand("SELECT id, \"Name\", \"Email\", \"CreatedAt\", \"DeletedAt\" FROM users WHERE \"Email\" IN ('lelcampos2009@gmail.com', 'lelcampos34@gmail.com')", conn);
using var reader = cmd.ExecuteReader();
while (reader.Read()) {
    Console.WriteLine($"ID: {reader[0]}, Name: {reader[1]}, Email: {reader[2]}, Created: {reader[3]}, Deleted: {reader[4]}");
}
