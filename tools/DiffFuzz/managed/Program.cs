using LibMagic.Managed;
var d = new Magic(MagicDatabase.Default, options: new MagicOptions { TimeZone = TimeZoneInfo.Utc });
var m = d.WithFlags(MagicFlags.MimeType);
static string H(string s) => Convert.ToHexString(System.Text.Encoding.Latin1.GetBytes(s)).ToLowerInvariant();
using var o = new StreamWriter(Console.OpenStandardOutput());
foreach (var p in File.ReadLines(args[0])) {
  var b = File.ReadAllBytes(p); string a, c;
  try { a = H(d.Identify(b).Description); } catch (Exception e) { a = "EXC:" + e.GetType().Name; }
  try { c = H(m.Identify(b).MimeType ?? ""); } catch (Exception e) { c = "EXC:" + e.GetType().Name; }
  o.WriteLine(a + "\t" + c); }
