using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Web.Http;
using ultrapos.Models;

namespace ultrapos.Controllers
{
    public class TransCoupenController : ApiController
    {
        private readonly string connString = ConfigurationManager.ConnectionStrings["MyConnection"].ConnectionString;

        // ✅ REDEEM COUPON
        [HttpPost]
        [Route("api/coupen/redeem")]
        public IHttpActionResult RedeemCoupon(TransCoupenModel model)
        {
            if (model == null)
                return Ok(new { Status = false, Message = "Invalid Request" });

            string finalMemberID = model.MemberID;

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    // ⭐ 1️⃣ Find member using MemberID or MobileNo
                    if (string.IsNullOrEmpty(finalMemberID))
                    {
                        if (string.IsNullOrEmpty(model.MobileNo))
                            return Ok(new { Status = false, Message = "MemberID or MobileNo required" });

                        string mob = model.MobileNo.Trim();

                        SqlCommand mobCmd = new SqlCommand(
                            "SELECT regNo FROM points_registration WHERE MobileNo1=@mob OR MobileNo2=@mob",
                            con);
                        mobCmd.Parameters.AddWithValue("@mob", mob);

                        object regObj = mobCmd.ExecuteScalar();
                        if (regObj != null)
                            finalMemberID = regObj.ToString();
                    }

                    if (string.IsNullOrEmpty(finalMemberID))
                        return Ok(new { Status = false, Message = "Member not found" });

                    // ⭐ 2️⃣ Get member details
                    SqlCommand cmdM = new SqlCommand(
                        "SELECT cardID, MemberName FROM points_registration WHERE regNo=@id", con);
                    cmdM.Parameters.AddWithValue("@id", finalMemberID);
                    SqlDataReader dr = cmdM.ExecuteReader();

                    if (!dr.Read())
                    {
                        dr.Close();
                        return Ok(new { Status = false, Message = "Member not found" });
                    }

                    string cardId = dr["cardID"].ToString();
                    string memberName = dr["MemberName"].ToString();
                    dr.Close();

                    // ⭐ 3️⃣ Get card rules
                    SqlCommand cmdR = new SqlCommand(@"
              SELECT PRAmount, PRPoints
FROM loyalty_card_master
WHERE cardID=@cid"
                , con);
                    cmdR.Parameters.AddWithValue("@cid", cardId);

                    SqlDataReader rr = cmdR.ExecuteReader();
                    if (!rr.Read())
                    {
                        rr.Close();
                        return Ok(new { Status = false, Message = "Card rules not found" });
                    }

                    decimal minPointsRedeem = Convert.ToDecimal(rr["PRPoints"]);
                    decimal prAmount = Convert.ToDecimal(rr["PRAmount"]);
                    decimal prPoints = Convert.ToDecimal(rr["PRPoints"]);
                    rr.Close();

                    if (prAmount <= 0 || prPoints <= 0)
                        return Ok(new
                        {
                            Status = false,
                            Message = "Card redeem configuration invalid"
                        });

                    // =====================================
                    // Calculate balances
                    // =====================================
                    decimal totalEarned = GetScalar(
                        con,
                        "SELECT ISNULL(SUM(cardPoints),0) FROM trans_points WHERE memberID=@id",
                        finalMemberID);

                    DateTime changeDate = new DateTime(2026, 7, 16);

                    // Total redeemed cash (for display)
                    decimal totalRedeemedCash = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue),0)
      FROM trans_coupen
      WHERE memberID=@id
      ",
                        finalMemberID);

                    // X1 : Transactions on or before 15-Jul-2026
                    decimal oldRedeemedPoints = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue * 2),0)
      FROM trans_coupen
      WHERE memberID=@id
      
      AND CAST(transDate AS DATE) <= @date",
                        finalMemberID,
                        new SqlParameter("@date", changeDate));

                    // X2 : Transactions after 15-Jul-2026
                    decimal newRedeemedCash = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue),0)
      FROM trans_coupen
      WHERE memberID=@id
      
      AND CAST(transDate AS DATE) > @date",
                        finalMemberID,
                        new SqlParameter("@date", changeDate));

                    decimal newRedeemedPoints = 0;

                    if (prAmount > 0 && prPoints > 0)
                    {
                        newRedeemedPoints = Math.Round(
                            (newRedeemedCash / prAmount) * prPoints,
                            2);
                    }

                    // Total redeemed points
                    decimal redeemedPoints = oldRedeemedPoints + newRedeemedPoints;

                    // Balance
                    decimal balancePoints = totalEarned - redeemedPoints;

                    if (balancePoints < 0)
                    {
                        balancePoints = 0;
                    }

                    balancePoints = Math.Round(balancePoints, 2);

                    // Cash balance
                    decimal balanceCash = 0;

                    if (balancePoints > 0 && prAmount > 0 && prPoints > 0)
                    {
                        balanceCash = Math.Round(
                            (balancePoints / prPoints) * prAmount,
                            4);
                    }
                    // ⭐ 5️⃣ Validation
                    decimal requestedCash = Convert.ToDecimal(model.CoupenValue);

                    if (requestedCash <= 0)
                        return Ok(new { Status = false, Message = "Enter valid redeem amount" });

                    // Redeem floor is driven purely by the card's own PRPoints
                    // config (minPointsRedeem), not a fixed AED amount. This lets
                    // the minimum scale correctly with each card's redeem rate
                    // instead of blocking small balances on low-rate cards.
                    if (balancePoints < minPointsRedeem)
                        return Ok(new
                        {
                            Status = false,
                            Message = $"Need minimum {minPointsRedeem} points to redeem"
                        });

                    if (requestedCash > balanceCash)
                        return Ok(new
                        {
                            Status = false,
                            Message = $"Insufficient balance. Max redeemable is ₹{balanceCash}"
                        });

                    // ⭐ 6️⃣ Redeem coupon (UPDATED PART ONLY)
                    decimal usedPoints = (requestedCash / prAmount) * prPoints;
                    string couponId = "CPN" + DateTime.Now.ToString("yyyyMMddHHmmssfff");

                    SqlCommand insertCmd = new SqlCommand(@"
                INSERT INTO trans_coupen
                (coupenID, memberID, transDate, coupenValue, Status, RedeemedDate)
                VALUES
                (@cid, @mid, GETDATE(), @value, 'Completed', GETDATE())", con);

                    insertCmd.Parameters.AddWithValue("@cid", couponId);
                    insertCmd.Parameters.AddWithValue("@mid", finalMemberID);
                    insertCmd.Parameters.AddWithValue("@value", requestedCash);

                    insertCmd.ExecuteNonQuery();

                    return Ok(new
                    {
                        Status = true,
                        Message = "Redeem successful",
                        CouponID = couponId,
                        RedeemedAmount = requestedCash,
                        RedeemedPoints = Math.Round(usedPoints, 4),
                        BalanceBefore = balanceCash,
                        BalanceNow = Math.Round(balanceCash - requestedCash, 4),
                        //PointValue = pointValue,
                        MemberID = finalMemberID,
                        MemberName = memberName
                    });
                }
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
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


        // ✅ GET COUPON LIST
        [HttpGet]
        [Route("api/coupen/list")]
        public IHttpActionResult GetCoupons()
        {
            var list = new List<object>();

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    string query = @"
                SELECT 
                    c.coupenID,
                    c.memberID,
                    c.transDate,
                    c.coupenValue,
                    pr.memberName AS MemberName
                FROM trans_coupen c
                LEFT JOIN points_registration pr ON c.memberID = pr.regNo
                ORDER BY c.transDate DESC
            ";

                    SqlCommand cmd = new SqlCommand(query, con);
                    con.Open();
                    SqlDataReader dr = cmd.ExecuteReader();

                    while (dr.Read())
                    {
                        list.Add(new
                        {
                            CoupenID = dr["coupenID"].ToString(),
                            MemberID = dr["memberID"].ToString(),
                            MemberName = dr["MemberName"] == DBNull.Value ? "" : dr["MemberName"].ToString(),
                            CoupenValue = Convert.ToDecimal(dr["coupenValue"]),
                            TransDate = Convert.ToDateTime(dr["transDate"]).ToString("yyyy-MM-dd HH:mm:ss"),
                            ResponseTime = DateTime.Now
                        });
                    }
                }

                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { Message = "Error occurred.", Exception = ex.Message });
            }
        }


        ///vowcher create///

        [HttpPost]
        [Route("api/coupen/create-voucher")]
        public IHttpActionResult CreateVoucher(TransCoupenModel model)
        {
            if (model == null || string.IsNullOrEmpty(model.MemberID))
                return Ok(new { Status = false, Message = "Invalid request" });

            // ✅ Validate device time (SQL safe)
            if (model.DeviceDateTime <= new DateTime(1753, 1, 1))
                return Ok(new { Status = false, Message = "Invalid device date & time" });

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    // 1️⃣ Member Info
                    SqlCommand cmdM = new SqlCommand(
                        "SELECT cardID, MemberName FROM points_registration WHERE regNo=@id", con);
                    cmdM.Parameters.AddWithValue("@id", model.MemberID);

                    SqlDataReader dr = cmdM.ExecuteReader();
                    if (!dr.Read())
                        return Ok(new { Status = false, Message = "Member not found" });

                    string cardId = dr["cardID"].ToString();
                    string memberName = dr["MemberName"].ToString();
                    dr.Close();

                    // 2️⃣ Card Rules
                    SqlCommand cmdR = new SqlCommand(
                        "SELECT PRPoints, PRAmount FROM loyalty_card_master WHERE cardID=@cid", con);
                    cmdR.Parameters.AddWithValue("@cid", cardId);

                    SqlDataReader rr = cmdR.ExecuteReader();
                    if (!rr.Read())
                        return Ok(new { Status = false, Message = "Card rules missing" });

                    decimal minPoints = Convert.ToDecimal(rr["PRPoints"]);
                    decimal prAmount = Convert.ToDecimal(rr["PRAmount"]);
                    decimal prPoints = Convert.ToDecimal(rr["PRPoints"]);
                    rr.Close();

                    DateTime changeDate = new DateTime(2026, 7, 16);

                    // Earned
                    // Earned Points
                    decimal earned = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(cardPoints),0)
      FROM trans_points
      WHERE memberID=@id",
                        model.MemberID);

                 //   DateTime changeDate = new DateTime(2026, 7, 15);

                    // Old vouchers (client logic)
                    decimal oldRedeemedPoints = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue * 2),0)
      FROM trans_coupen
      WHERE memberID=@id
      AND CAST(transDate AS DATE) <= @date",
                        model.MemberID,
                        new SqlParameter("@date", changeDate));

                    // New vouchers
                    decimal newRedeemedCash = GetScalar(
                        con,
                        @"SELECT ISNULL(SUM(coupenValue),0)
      FROM trans_coupen
      WHERE memberID=@id
      AND Status IN ('New','Completed')
      AND CAST(transDate AS DATE) > @date",
                        model.MemberID,
                        new SqlParameter("@date", changeDate));

                    decimal newRedeemedPoints = 0;

                    if (prAmount > 0 && prPoints > 0)
                    {
                        newRedeemedPoints = Math.Round(
                            (newRedeemedCash / prAmount) * prPoints,
                            2);
                    }

                    decimal redeemedPoints = oldRedeemedPoints + newRedeemedPoints;

                    decimal balancePoints = earned - redeemedPoints;

                    if (balancePoints < 0)
                        balancePoints = 0;

                    balancePoints = Math.Round(balancePoints, 2);



                    // Validate minimum balance
                    if (balancePoints < minPoints)
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = $"Minimum {minPoints} points required to create a voucher. Your balance is {balancePoints} points."
                        });
                    }

                   
                    // 4️⃣ Requested points
                    // 4️⃣ Requested points
                    decimal reqPoints = model.CoupenValue;

                    if (reqPoints <= 0)
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = "Enter valid points"
                        });
                    }

                    // Minimum redeemable points
                    if (reqPoints < minPoints)
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = $"Minimum redeemable points is {minPoints}"
                        });
                    }

                    // Cannot redeem more than available balance
                    if (reqPoints > balancePoints)
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = $"Maximum available points is {balancePoints}"
                        });
                    }

                    decimal reqValue =
     Math.Round((reqPoints / prPoints) * prAmount, 4);

                    string voucherID = "VCH" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");

                    // 5️⃣ INSERT → DEVICE TIME + GPS
                    SqlCommand cmd = new SqlCommand(@"
                INSERT INTO trans_coupen
                (coupenID, memberID, transDate, coupenValue, Status, latitude, longitude)
                VALUES
                (@cid, @mid, @tdate, @val, 'New', @lat, @lng)", con);

                    cmd.Parameters.AddWithValue("@cid", voucherID);
                    cmd.Parameters.AddWithValue("@mid", model.MemberID);
                    cmd.Parameters.AddWithValue("@tdate", DateTime.UtcNow); // ✅ DEVICE TIME
                    cmd.Parameters.AddWithValue("@val", reqValue);
                    cmd.Parameters.AddWithValue("@lat", model.Latitude);
                    cmd.Parameters.AddWithValue("@lng", model.Longitude);
                    cmd.ExecuteNonQuery();

                    return Ok(new
                    {
                        Status = true,
                        Message = "Voucher created successfully",
                        VoucherID = voucherID,
                        MemberName = memberName,
                        VoucherValue = reqValue,
                        PointsUsed = reqPoints,
                        BalanceNow = balancePoints - reqPoints,

                        // ✅ DEVICE INFO RETURNED
                        DeviceDateTime = model.DeviceDateTime,
                        Latitude = model.Latitude,
                        Longitude = model.Longitude,
                        Source = "Customer Device (Google Location)"
                    });
                }
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }


        // Helper
       

        // ✅ Helper method (only once)

//member vowcher list 

        [HttpGet]
        [Route("api/coupen/list/{memberId}")]
        public IHttpActionResult GetVouchersByMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId))
                return Ok(new { Status = false, Message = "Member ID required" });

            var vouchers = new List<object>();

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    string query = @"
                SELECT 
                    t.coupenID, 
                    t.memberID,
                    ROUND(t.coupenValue, 2) AS coupenValue,
                    t.transDate,
                    ISNULL(p.memberName, '') AS MemberName,
                    t.Status
                FROM trans_coupen t
                LEFT JOIN points_registration p 
                    ON t.memberID = p.regNo
                WHERE t.memberID = @mid 
                  AND t.Status = 'New'
                ORDER BY t.transDate DESC";

                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@mid", memberId);

                    SqlDataReader dr = cmd.ExecuteReader();

                    while (dr.Read())
                    {
                        vouchers.Add(new
                        {
                            VoucherID = dr["coupenID"]?.ToString(),
                            MemberID = dr["memberID"]?.ToString(),
                            MemberName = dr["MemberName"]?.ToString(),   // ← From points_registration
                            VoucherValue = Convert.ToDecimal(dr["coupenValue"]),
                            Status = dr["Status"]?.ToString(),
                            TransDate = Convert.ToDateTime(dr["transDate"])
                                         .ToString("yyyy-MM-dd HH:mm:ss")
                        });
                    }
                }

                if (vouchers.Count == 0)
                {
                    return Ok(new
                    {
                        Status = false,
                        Message = "No active vouchers found for this member.",
                        MemberID = memberId
                    });
                }

                return Ok(new
                {
                    Status = true,
                    MemberID = memberId,
                    TotalVouchers = vouchers.Count,
                    Vouchers = vouchers,
                    ResponseTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                });
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }
//update vowcher
        [HttpPut]
        [Route("api/coupen/update-status")]
        public IHttpActionResult UpdateVoucherStatus(UpdateVoucherRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.VoucherID))
                return Ok(new { Status = false, Message = "Voucher ID required" });

            if (string.IsNullOrEmpty(request.InvoiceID))
                return Ok(new { Status = false, Message = "Invoice ID required" });

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    // 1️⃣ Get Voucher + Member Details
                    string voucherInfoQuery = @"
                SELECT c.Status, c.memberID, ISNULL(pr.MemberName, '') AS MemberName
                FROM trans_coupen c
                LEFT JOIN points_registration pr ON c.memberID = pr.regNo
                WHERE c.coupenID = @id";

                    string currentStatus = null;
                    string memberID = null;
                    string memberName = "";

                    using (SqlCommand cmd = new SqlCommand(voucherInfoQuery, con))
                    {
                        cmd.Parameters.AddWithValue("@id", request.VoucherID);
                        var reader = cmd.ExecuteReader();

                        if (!reader.Read())
                            return Ok(new { Status = false, Message = "Voucher not found" });

                        currentStatus = reader["Status"].ToString();
                        memberID = reader["memberID"].ToString();
                        memberName = reader["MemberName"].ToString();
                        reader.Close();
                    }

                    // 2️⃣ Check if voucher already completed
                    if (currentStatus == "Completed")
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = "Voucher already used. Cannot redeem again.",
                            MemberName = memberName
                        });
                    }

                    // 3️⃣ Check duplicate usage (voucher_usage)
                    string checkUsageQuery = @"SELECT COUNT(*) FROM voucher_usage WHERE VoucherID=@id OR InvoiceID=@invoiceId";
                    using (SqlCommand cmdCheck = new SqlCommand(checkUsageQuery, con))
                    {
                        cmdCheck.Parameters.AddWithValue("@id", request.VoucherID);
                        cmdCheck.Parameters.AddWithValue("@invoiceId", request.InvoiceID);
                        int count = (int)cmdCheck.ExecuteScalar();

                        if (count > 0)
                        {
                            return Ok(new
                            {
                                Status = false,
                                Message = "Voucher already redeemed earlier or InvoiceID already used.",
                                MemberName = memberName
                            });
                        }
                    }

                    // 4️⃣ Now update voucher status and insert usage
                    string updateQuery = @"UPDATE trans_coupen 
                                   SET Status='Completed', RedeemedDate=@UsedDate
                                   WHERE coupenID=@id";

                    using (SqlCommand cmd = new SqlCommand(updateQuery, con))
                    {
                        cmd.Parameters.AddWithValue("@id", request.VoucherID);
                        cmd.Parameters.AddWithValue("@UsedDate", request.Date);
                        cmd.ExecuteNonQuery();
                    }

                    string insertQuery = @"INSERT INTO voucher_usage (VoucherID, InvoiceID, UsedDate)
                                   VALUES (@VoucherID, @InvoiceID, @UsedDate)";

                    using (SqlCommand cmd2 = new SqlCommand(insertQuery, con))
                    {
                        cmd2.Parameters.AddWithValue("@VoucherID", request.VoucherID);
                        cmd2.Parameters.AddWithValue("@InvoiceID", request.InvoiceID);
                        cmd2.Parameters.AddWithValue("@UsedDate", request.Date);
                        cmd2.ExecuteNonQuery();
                    }

                    return Ok(new
                    {
                        Status = true,
                        Message = "Voucher marked as Completed successfully",
                        VoucherID = request.VoucherID,
                        InvoiceID = request.InvoiceID,
                        MemberID = memberID,
                        MemberName = memberName,
                        UpdatedStatus = "Completed",
                        UsedDate = request.Date
                    });
                }
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }

//vowcher details
        [HttpGet]
        [Route("api/coupen/details/{voucherId}")]
        public IHttpActionResult GetVoucherDetails(string voucherId)
        {
            if (string.IsNullOrEmpty(voucherId))
                return Ok(new { Status = false, Message = "Voucher ID required" });

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    string query = @"
                SELECT 
                    t.coupenID,
                    ROUND(t.coupenValue, 2) AS coupenValue,
                    t.Status,
                    t.transDate,
                    t.RedeemedDate,
                    p.regNo,
                    ISNULL(p.memberName, '') AS memberName,
                    ISNULL(p.mobileNo1, '') AS mobileNo1
                FROM trans_coupen t
                LEFT JOIN points_registration p 
                    ON t.memberID = p.regNo
                WHERE t.coupenID = @vid";

                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@vid", voucherId);

                    SqlDataReader dr = cmd.ExecuteReader();

                    if (!dr.Read())
                        return Ok(new { Status = false, Message = "Voucher not found" });

                    var data = new
                    {
                        Status = true,

                        VoucherID = dr["coupenID"]?.ToString(),
                        VoucherValue = Convert.ToDecimal(dr["coupenValue"]),
                        VoucherStatus = dr["Status"]?.ToString(),

                        TransDate = Convert.ToDateTime(dr["transDate"])
                                        .ToString("yyyy-MM-dd HH:mm:ss"),

                        RedeemedDate = dr["RedeemedDate"] == DBNull.Value
                                        ? null
                                        : Convert.ToDateTime(dr["RedeemedDate"])
                                            .ToString("yyyy-MM-dd HH:mm:ss"),

                        // 👤 Member details
                        MemberID = dr["regNo"]?.ToString(),
                        MemberName = dr["memberName"]?.ToString(),
                        MobileNo = dr["mobileNo1"]?.ToString(),

                        ResponseTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                    };

                    return Ok(data);
                }
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }

//vowcher convert used to new

        [HttpPut]
        [Route("api/coupen/revert")]
        public IHttpActionResult RevertVoucher(RevertVoucherRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.VoucherID))
                return Ok(new { Status = false, Message = "Voucher ID required" });

            if (string.IsNullOrEmpty(request.InvoiceID))
                return Ok(new { Status = false, Message = "Invoice ID required" });

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    // 1️⃣ Check voucher + usage exists
                    string checkQuery = @"
                SELECT c.Status, c.memberID, ISNULL(p.MemberName,'') AS MemberName
                FROM trans_coupen c
                LEFT JOIN voucher_usage v ON c.coupenID = v.VoucherID
                LEFT JOIN points_registration p ON c.memberID = p.regNo
                WHERE c.coupenID=@vid AND v.InvoiceID=@inv";

                    string status = "";
                    string memberID = "";
                    string memberName = "";

                    using (SqlCommand cmd = new SqlCommand(checkQuery, con))
                    {
                        cmd.Parameters.AddWithValue("@vid", request.VoucherID);
                        cmd.Parameters.AddWithValue("@inv", request.InvoiceID);

                        var dr = cmd.ExecuteReader();
                        if (!dr.Read())
                            return Ok(new { Status = false, Message = "Voucher usage not found" });

                        status = dr["Status"].ToString();
                        memberID = dr["memberID"].ToString();
                        memberName = dr["MemberName"].ToString();
                        dr.Close();
                    }

                    if (status != "Completed")
                        return Ok(new
                        {
                            Status = false,
                            Message = "Voucher is not in Completed state",
                            MemberName = memberName
                        });

                    // 2️⃣ Revert voucher status
                    string revertVoucherQuery = @"
                UPDATE trans_coupen
                SET Status='New', RedeemedDate=NULL
                WHERE coupenID=@vid";

                    using (SqlCommand cmd = new SqlCommand(revertVoucherQuery, con))
                    {
                        cmd.Parameters.AddWithValue("@vid", request.VoucherID);
                        cmd.ExecuteNonQuery();
                    }

                    // 3️⃣ Remove voucher usage
                    string deleteUsageQuery = @"
                DELETE FROM voucher_usage
                WHERE VoucherID=@vid AND InvoiceID=@inv";

                    using (SqlCommand cmd = new SqlCommand(deleteUsageQuery, con))
                    {
                        cmd.Parameters.AddWithValue("@vid", request.VoucherID);
                        cmd.Parameters.AddWithValue("@inv", request.InvoiceID);
                        cmd.ExecuteNonQuery();
                    }

                    return Ok(new
                    {
                        Status = true,
                        Message = "Voucher reverted successfully. You can reuse this voucher.",
                        VoucherID = request.VoucherID,
                        InvoiceID = request.InvoiceID,
                        MemberID = memberID,
                        MemberName = memberName,
                        CurrentStatus = "New",
                        Time = DateTime.Now
                    });
                }
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }


        // admin point add check
        [HttpPost]
        [Route("api/admin/points/check-or-add")]
        public IHttpActionResult CheckOrAddPoints(AddPointsRequest model)
        {
            if (model == null || string.IsNullOrEmpty(model.InvoiceNo))
                return Ok(new { Status = false, Message = "InvoiceNo required" });

            if (string.IsNullOrEmpty(model.MemberID) && string.IsNullOrEmpty(model.MobileNo))
                return Ok(new { Status = false, Message = "MemberID or MobileNo required" });

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    // 1️⃣ CHECK: Invoice already has points?
                    SqlCommand chk = new SqlCommand(@"
                SELECT TOP 1 memberID, cardPoints, updateDateTime
                FROM trans_points
                WHERE invoiceNo=@inv", con);

                    chk.Parameters.AddWithValue("@inv", model.InvoiceNo);

                    SqlDataReader chkDr = chk.ExecuteReader();

                    if (chkDr.Read())
                    {
                        return Ok(new
                        {
                            Status = true,
                            Message = "Points already added for this invoice",
                            InvoiceNo = model.InvoiceNo,
                            MemberID = chkDr["memberID"].ToString(),
                            Points = Convert.ToDecimal(chkDr["cardPoints"]),
                            AddedDate = Convert.ToDateTime(chkDr["updateDateTime"])
                                            .ToString("yyyy-MM-dd HH:mm:ss")
                        });
                    }
                    chkDr.Close();

                    // 2️⃣ Resolve MemberID
                    string memberID = model.MemberID;

                    if (string.IsNullOrEmpty(memberID))
                    {
                        SqlCommand mobCmd = new SqlCommand(
                            "SELECT regNo FROM points_registration WHERE MobileNo1=@mob OR MobileNo2=@mob",
                            con);
                        mobCmd.Parameters.AddWithValue("@mob", model.MobileNo);

                        object obj = mobCmd.ExecuteScalar();
                        if (obj == null)
                            return Ok(new { Status = false, Message = "Member not found" });

                        memberID = obj.ToString();
                    }

                    // 3️⃣ Get earning rule
                    SqlCommand ruleCmd = new SqlCommand(@"
                SELECT l.PCAmount, l.PCPoints
                FROM points_registration p
                JOIN loyalty_card_master l ON p.cardID = l.cardID
                WHERE p.regNo=@mid", con);

                    ruleCmd.Parameters.AddWithValue("@mid", memberID);
                    SqlDataReader dr = ruleCmd.ExecuteReader();

                    if (!dr.Read())
                        return Ok(new { Status = false, Message = "Card rule not found" });

                    decimal pcAmount = Convert.ToDecimal(dr["PCAmount"]);
                    decimal pcPoints = Convert.ToDecimal(dr["PCPoints"]);
                    dr.Close();

                    if (pcAmount <= 0 || pcPoints <= 0)
                        return Ok(new { Status = false, Message = "Invalid card configuration" });

                    // 4️⃣ Calculate points
                    decimal earnedPoints =
                        Math.Round((model.BillAmount / pcAmount) * pcPoints, 2);

                    // 5️⃣ Insert points
                    SqlCommand ins = new SqlCommand(@"
                INSERT INTO trans_points
                (invoiceNo, memberID, cardAmount, cardPoints, crzStatus, updateDateTime)
                VALUES
                (@inv, @mid, @amt, @pts, 'MANUAL', @dt)", con);

                    ins.Parameters.AddWithValue("@inv", model.InvoiceNo);
                    ins.Parameters.AddWithValue("@mid", memberID);
                    ins.Parameters.AddWithValue("@amt", model.BillAmount);
                    ins.Parameters.AddWithValue("@pts", earnedPoints);
                    ins.Parameters.AddWithValue("@dt", model.DeviceDateTime);

                    ins.ExecuteNonQuery();

                    return Ok(new
                    {
                        Status = true,
                        Message = "Points added now",
                        InvoiceNo = model.InvoiceNo,
                        MemberID = memberID,
                        MobileNo = model.MobileNo,
                        BillAmount = model.BillAmount,
                        PointsAdded = earnedPoints,
                        AddedDate = model.DeviceDateTime.ToString("yyyy-MM-dd HH:mm:ss")
                    });
                }
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }


        [HttpGet]
        [Route("api/coupen/list-all/{memberId}")]
        public IHttpActionResult GetAllVouchersByMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId))
                return Ok(new { Status = false, Message = "Member ID required" });

            var vouchers = new List<object>();

            try
            {
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    string query = @"
                SELECT 
                    t.coupenID, 
                    t.memberID,
                    ROUND(t.coupenValue, 2) AS coupenValue,
                    t.transDate,
                    t.RedeemedDate,
                    ISNULL(p.memberName, '') AS MemberName,
                    t.Status
                FROM trans_coupen t
                LEFT JOIN points_registration p 
                    ON t.memberID = p.regNo
                WHERE t.memberID = @mid
                ORDER BY 
                    CASE WHEN t.Status = 'New' THEN 0 ELSE 1 END,
                    ISNULL(t.RedeemedDate, t.transDate) DESC";

                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@mid", memberId);

                    SqlDataReader dr = cmd.ExecuteReader();

                    while (dr.Read())
                    {
                        vouchers.Add(new
                        {
                            VoucherID = dr["coupenID"]?.ToString(),
                            MemberID = dr["memberID"]?.ToString(),
                            MemberName = dr["MemberName"]?.ToString(),
                            VoucherValue = Convert.ToDecimal(dr["coupenValue"]),
                            Status = dr["Status"]?.ToString(),

                            CreatedDate = Convert.ToDateTime(dr["transDate"])
                                            .ToString("yyyy-MM-dd HH:mm:ss"),

                            RedeemedDate = dr["RedeemedDate"] == DBNull.Value
                                            ? null
                                            : Convert.ToDateTime(dr["RedeemedDate"])
                                                .ToString("yyyy-MM-dd HH:mm:ss")
                        });
                    }
                }

                if (vouchers.Count == 0)
                {
                    return Ok(new
                    {
                        Status = false,
                        Message = "No vouchers found for this member.",
                        MemberID = memberId
                    });
                }

                return Ok(new
                {
                    Status = true,
                    MemberID = memberId,
                    TotalVouchers = vouchers.Count,
                    Vouchers = vouchers,
                    ResponseTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                });
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }



    }
}