using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Http;
using ultrapos.Models;

namespace ultrapos.Controllers
{
    public class TransPointsController : ApiController
    {
        private string connString = ConfigurationManager.ConnectionStrings["MyConnection"].ConnectionString;

        // =======================================================
        // 1️⃣ ADD POINTS TRANSACTION
        // =======================================================
        [HttpPost]
        [Route("api/transpoints/add")]
        public IHttpActionResult AddTransPoints(TransPointsModel tp)
        {
            using (SqlConnection con = new SqlConnection(connString))
            {
                con.Open();

                // Get Member Card ID
                object cardIdObj = ExecuteScalar(con,
                    "SELECT cardID FROM points_registration WHERE regNo=@regNo",
                    new SqlParameter("@regNo", tp.MemberID));

                if (cardIdObj == null)
                    return BadRequest($"Member '{tp.MemberID}' does not exist.");

                string cardId = cardIdObj.ToString();

                // Get PCAmount & PCPoints
                SqlDataReader dr = ExecuteReader(con,
                    "SELECT PCAmount, PCPoints FROM loyalty_card_master WHERE cardID=@cid",
                    new SqlParameter("@cid", cardId));

                if (!dr.Read())
                    return BadRequest($"Card '{cardId}' not found.");

                decimal pcAmount = Convert.ToDecimal(dr["PCAmount"]);
                decimal pcPoints = Convert.ToDecimal(dr["PCPoints"]);
                dr.Close();

                // Calculate earned points
                decimal earnedPoints = ((decimal)tp.CardAmount / pcAmount) * pcPoints;

                // Insert transaction
                string insert = @"
                    INSERT INTO trans_points
                        (invoiceNo, memberID, cardAmount, cardPoints, crzStatus, updateDateTime, crzTransID)
                    VALUES
                        (@invoice, @member, @amount, @points, @status, @date, @transID)";

                SqlCommand insertCmd = new SqlCommand(insert, con);
                insertCmd.Parameters.AddWithValue("@invoice", tp.InvoiceNo);
                insertCmd.Parameters.AddWithValue("@member", tp.MemberID);
                insertCmd.Parameters.AddWithValue("@amount", tp.CardAmount);
                insertCmd.Parameters.AddWithValue("@points", earnedPoints);
                insertCmd.Parameters.AddWithValue("@status", tp.CrzStatus ?? (object)DBNull.Value);
                insertCmd.Parameters.AddWithValue("@date", DateTime.Now);
                insertCmd.Parameters.AddWithValue("@transID", tp.CrzTransID ?? (object)DBNull.Value);
                insertCmd.ExecuteNonQuery();

               

                return Ok(new
                {
                    Status = true,
                    Message = "Points added successfully",
                    MemberID = tp.MemberID,
                    CardID = cardId,
                    EarnedPoints = Math.Round(earnedPoints, 2)
                });
            }
        }


        // =======================================================
        // 2️⃣ LIST ALL POINT TRANSACTIONS
        // =======================================================
        [HttpGet]
        [Route("api/transpoints/list")]
        public IHttpActionResult GetTransPoints()
        {
            List<object> list = new List<object>();

            using (SqlConnection con = new SqlConnection(connString))
            {
                con.Open();
                string query = @"
                    SELECT tp.*, pr.memberName, pr.cardID
                    FROM trans_points tp
                    LEFT JOIN points_registration pr 
                    ON tp.memberID = pr.regNo
                    ORDER BY tp.updateDateTime DESC";

                SqlDataReader dr = ExecuteReader(con, query);

                while (dr.Read())
                {
                    list.Add(new
                    {
                        InvoiceNo = dr["invoiceNo"],
                        MemberID = dr["memberID"],
                        MemberName = dr["memberName"],
                        CardID = dr["cardID"],
                        CardAmount = dr["cardAmount"],
                        CardPoints = dr["cardPoints"],
                        CrzStatus = dr["crzStatus"],
                        UpdateDateTime = dr["updateDateTime"],
                        CrzTransID = dr["crzTransID"]
                    });
                }
            }

            return Ok(new { Status = true, Transactions = list });
        }


        // =======================================================
        // 3️⃣ GET POINTS SUMMARY BY MEMBERID OR MOBILE
        // =======================================================
        [HttpGet]
        [Route("api/members/points-summary/{input}")]
        public IHttpActionResult GetPointsSummary(string input)
        {
            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    // Normalize mobile
                    string clean = new string(input.Where(char.IsDigit).ToArray());

                    string query = @"
            SELECT regNo, memberName, cardID
            FROM points_registration
            WHERE regNo=@x
               OR REPLACE(REPLACE(REPLACE(MobileNo1,' ',''),'-',''),'+','')=@m";

                    SqlDataReader dr = ExecuteReader(con, query,
                        new SqlParameter("@x", input),
                        new SqlParameter("@m", clean));

                    if (!dr.Read())
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = "Member not found"
                        });
                    }

                    string memberId = dr["regNo"].ToString();
                    string memberName = dr["memberName"].ToString();
                    string cardId = dr["cardID"].ToString();
                    dr.Close();

                    // Earned Points
                    decimal earnedPoints = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(cardPoints),0)
                  FROM trans_points
                  WHERE memberID=@id",
                        memberId);

                    // Card Rules
                    SqlDataReader cardDr = ExecuteReader(
                        con,
                        @"SELECT PRAmount,PRPoints
                  FROM loyalty_card_master
                  WHERE cardID=@cid",
                        new SqlParameter("@cid", cardId));

                    if (!cardDr.Read())
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = "Card rule not found"
                        });
                    }

                    decimal prAmount = Convert.ToDecimal(cardDr["PRAmount"]);
                    decimal prPoints = Convert.ToDecimal(cardDr["PRPoints"]);
                    cardDr.Close();

                    DateTime changeDate = new DateTime(2026, 7, 16);

                    // Total Redeemed Cash
                    decimal redeemedCash = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue),0)
                  FROM trans_coupen
                  WHERE memberID=@id
                  AND Status IN ('New','Completed')",
                        memberId);

                    // Old Rule
                    decimal oldRedeemedPoints = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue*2),0)
                  FROM trans_coupen
                  WHERE memberID=@id
                  
                  AND CAST(transDate AS DATE)<=@date",
                        memberId,
                        new SqlParameter("@date", changeDate));

                    // New Rule Cash
                    decimal newRedeemedCash = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue),0)
                  FROM trans_coupen
                  WHERE memberID=@id
                  AND Status IN ('New','Completed')
                  AND CAST(transDate AS DATE)>@date",
                        memberId,
                        new SqlParameter("@date", changeDate));

                    decimal newRedeemedPoints = 0;

                    if (prAmount > 0 && prPoints > 0)
                    {
                        newRedeemedPoints = Math.Round(
                            (newRedeemedCash / prAmount) * prPoints,
                            2);
                    }

                    decimal redeemedPoints = Math.Round(
                        oldRedeemedPoints + newRedeemedPoints,
                        2);

                    decimal balancePoints = earnedPoints - redeemedPoints;

                    if (balancePoints < 0)
                        balancePoints = 0;

                    balancePoints = Math.Round(balancePoints, 2);

                    decimal cashEquivalent = 0;

                    if (balancePoints > 0 && prAmount > 0 && prPoints > 0)
                    {
                        cashEquivalent = Math.Round(
                            (balancePoints / prPoints) * prAmount,
                            2);
                    }

                    return Ok(new
                    {
                        Status = true,
                        MemberID = memberId,
                        MemberName = memberName,
                        CardID = cardId,
                        EarnedPoints = Math.Round(earnedPoints, 2),
                        RedeemedCash = Math.Round(redeemedCash, 2),
                        RedeemedPoints = redeemedPoints,
                        BalancePoints = balancePoints,
                        PRAmount = prAmount,
                        PRPoints = prPoints,
                        CashEquivalent = cashEquivalent
                    });
                }
            }
            catch (Exception ex)
            {
                return Ok(new
                {
                    Status = false,
                    Message = ex.Message
                });
            }
        }
        private decimal GetScalar(SqlConnection con, string sql, string param, params SqlParameter[] p)
        {
            using (SqlCommand cmd = new SqlCommand(sql, con))
            {
                cmd.Parameters.AddWithValue("@id", param);

                if (p != null && p.Length > 0)
                {
                    cmd.Parameters.AddRange(p);
                }

                object result = cmd.ExecuteScalar();

                if (result == null || result == DBNull.Value)
                    return 0m;

                return Convert.ToDecimal(result);
            }
        }

        private SqlDataReader ExecuteReader(SqlConnection con, string sql, params SqlParameter[] p)
        {
            SqlCommand cmd = new SqlCommand(sql, con);
            if (p != null) cmd.Parameters.AddRange(p);
            return cmd.ExecuteReader();
        }

        private object ExecuteScalar(SqlConnection con, string sql, params SqlParameter[] p)
        {
            using (SqlCommand cmd = new SqlCommand(sql, con))
            {
                if (p != null) cmd.Parameters.AddRange(p);
                return cmd.ExecuteScalar();
            }
        }

        [HttpGet]
        [Route("api/transpoints/history/{input}")]
        public IHttpActionResult GetPointsHistory(string input)
        {
            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    // 1️⃣ Normalize input – keep only digits (mobile)
                    string cleanMobile = new string(input.Where(char.IsDigit).ToArray());

                    // 2️⃣ Fetch member by regNo OR mobile
                    string memberQuery = @"
                SELECT p.regNo, p.memberName, p.cardID,
       l.PRAmount,
       l.PRPoints
                FROM points_registration p
                JOIN loyalty_card_master l ON p.cardID = l.cardID
                WHERE p.regNo = @input
                   OR REPLACE(REPLACE(REPLACE(p.MobileNo1,' ',''),'-',''),'(',')') = @mobile";

                    SqlCommand memberCmd = new SqlCommand(memberQuery, con);
                    memberCmd.Parameters.AddWithValue("@input", input);
                    memberCmd.Parameters.AddWithValue("@mobile", cleanMobile);

                    SqlDataReader ruleDr = memberCmd.ExecuteReader();

                    if (!ruleDr.Read())
                        return Ok(new { Status = false, Message = "Member not found" });

                    string memberId = ruleDr["regNo"].ToString();
                    string memberName = ruleDr["memberName"].ToString();
                    string cardId = ruleDr["cardID"].ToString();
                    decimal prAmount = Convert.ToDecimal(ruleDr["PRAmount"]);
                    decimal prPoints = Convert.ToDecimal(ruleDr["PRPoints"]);
                    ruleDr.Close();

                    // 3️⃣ History (Earn + Redeem with RedeemedDate)
                    string historyQuery = @"
                SELECT 
                    tp.InvoiceNo AS InvoiceNo,
                    tp.CardAmount,
                    tp.CardPoints,
                    tp.UpdateDateTime AS UpdateDateTime,
                    'Earn' AS Type
                FROM trans_points tp
                WHERE tp.MemberID = @memberId

                UNION ALL

                SELECT 
                    tc.CoupenID AS InvoiceNo,
                    tc.CoupenValue AS CardAmount,
                    ((tc.CoupenValue / @prAmount) * @prPoints) AS CardPoints,
                    ISNULL(tc.RedeemedDate, tc.transDate) AS UpdateDateTime,
                    'Redeem' AS Type
                FROM trans_coupen tc
                WHERE tc.memberID = @memberId
                  AND tc.Status = 'Completed'

                ORDER BY UpdateDateTime DESC";

                    SqlCommand cmd = new SqlCommand(historyQuery, con);
                    cmd.Parameters.AddWithValue("@memberId", memberId);
                    cmd.Parameters.AddWithValue("@prAmount", prAmount);
                    cmd.Parameters.AddWithValue("@prPoints", prPoints);

                    SqlDataReader dr = cmd.ExecuteReader();
                    List<object> history = new List<object>();

                    while (dr.Read())
                    {
                        decimal points = Convert.ToDecimal(dr["CardPoints"]);
                        decimal cashValue = 0;

                        if (prPoints > 0)
                            cashValue = Math.Round((points / prPoints) * prAmount, 2);

                        history.Add(new
                        {
                            MemberID = memberId,
                            MemberName = memberName,
                            CardID = cardId,
                            Type = dr["Type"].ToString(), // Earn / Redeem
                            InvoiceNo = dr["InvoiceNo"].ToString(),
                            Amount = Convert.ToDecimal(dr["CardAmount"]),
                            Points = Math.Round(points, 2),
                            MoneyValue = cashValue,
                            PRAmount = prAmount,
                            PRPoints = prPoints,
                            Date = Convert.ToDateTime(dr["UpdateDateTime"])
                                    .ToString("yyyy-MM-dd HH:mm:ss")
                        });
                    }

                    return Ok(new
                    {
                        Status = true,
                        MemberID = memberId,
                        MemberName = memberName,
                        CardID = cardId,
                        PRAmount = prAmount,
                        PRPoints = prPoints,
                        History = history,
                        TotalTransactions = history.Count
                    });
                }
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }


    }
}
