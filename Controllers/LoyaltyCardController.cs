using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Web.Http;
using ultrapos.Models;

namespace ultrapos.Controllers
{
    public class LoyaltyCardController : ApiController
    {
        private readonly string connString = ConfigurationManager.ConnectionStrings["MyConnection"].ConnectionString;

        // POST: api/loyaltycard/add
        [HttpPost]
        [Route("api/loyaltycard/add")]
        public IHttpActionResult AddLoyaltyCard(LoyaltyCardModel card)
        {
            if (card == null)
                return BadRequest("Invalid request data");

            using (SqlConnection con = new SqlConnection(connString))
            {
                con.Open();

                // Get last CardID
                string getLastIdQuery = "SELECT TOP 1 cardID FROM loyalty_card_master ORDER BY cardID DESC";
                SqlCommand getCmd = new SqlCommand(getLastIdQuery, con);
                object lastIdObj = getCmd.ExecuteScalar();

                int nextNumber = 1001;
                if (lastIdObj != null)
                {
                    string lastId = lastIdObj.ToString();
                    if (lastId.StartsWith("CARD"))
                    {
                        int lastNum = int.Parse(lastId.Substring(4));
                        nextNumber = lastNum + 1;
                    }
                }

                string newCardID = "CARD" + nextNumber;

                // Insert record (including PointValue)
                string insertQuery = @"
    INSERT INTO loyalty_card_master
        (cardID, cardType, cardDescription, PCAmount, PCPoints, PRPoints, PRAmount)
    VALUES
        (@cardID, @cardType, @cardDescription, @PCAmount, @PCPoints, @PRPoints, @PRAmount)";

                SqlCommand cmd = new SqlCommand(insertQuery, con);
                cmd.Parameters.AddWithValue("@cardID", newCardID);
                cmd.Parameters.AddWithValue("@cardType", card.CardType ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@cardDescription", card.CardDescription ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@PCAmount", card.PCAmount);
                cmd.Parameters.AddWithValue("@PCPoints", card.PCPoints);
                cmd.Parameters.AddWithValue("@PRPoints", card.PRPoints);
                cmd.Parameters.AddWithValue("@PRAmount", card.PRAmount);
               // cmd.Parameters.AddWithValue("@PointValue", card.PointValue);

                cmd.ExecuteNonQuery();

                // Return success response
                return Ok(new
                {
                    Status = true,
                    Message = "Loyalty card added successfully",
                    CardID = newCardID,
                    CardType = card.CardType,
                    CardDescription = card.CardDescription,
                    PCAmount = card.PCAmount,
                    PCPoints = card.PCPoints,
                    PRPoints = card.PRPoints,
                    PRAmount = card.PRAmount,
                    //PointValue = card.PointValue,
                    ResponseTime = DateTime.Now
                });
            }
        }

        // GET: api/loyaltycard/list
        [HttpGet]
        [Route("api/loyaltycard/list")]
        public IHttpActionResult GetLoyaltyCards()
        {
            List<object> cards = new List<object>();
            using (SqlConnection con = new SqlConnection(connString))
            {
                string query = "SELECT * FROM loyalty_card_master ORDER BY cardID";
                SqlCommand cmd = new SqlCommand(query, con);
                con.Open();
                SqlDataReader dr = cmd.ExecuteReader();

                while (dr.Read())
                {
                    cards.Add(new
                    {
                        CardID = dr["cardID"].ToString(),
                        CardType = dr["cardType"].ToString(),
                        CardDescription = dr["cardDescription"].ToString(),
                        PCAmount = dr["PCAmount"],
                        PCPoints = dr["PCPoints"],
                        PRPoints = dr["PRPoints"],
                        PRAmount = dr["PRAmount"],
                        //PointValue = dr["PointValue"]
                    });
                }
            }
            return Ok(cards);
        }


        [HttpDelete]
        [Route("api/loyaltycard/delete/{cardId}")]
        public IHttpActionResult DeleteCard(string cardId)
        {
            if (string.IsNullOrEmpty(cardId))
                return BadRequest("CardID is required.");

            using (SqlConnection con = new SqlConnection(connString))
            {
                con.Open();

                // Check if card exists
                string checkQuery = "SELECT COUNT(*) FROM loyalty_card_master WHERE cardID=@cardId";
                SqlCommand checkCmd = new SqlCommand(checkQuery, con);
                checkCmd.Parameters.AddWithValue("@cardId", cardId);

                int count = Convert.ToInt32(checkCmd.ExecuteScalar());

                if (count == 0)
                {
                    return Ok(new { Status = false, Message = "Card not found." });
                }

                // Delete card
                string deleteQuery = "DELETE FROM loyalty_card_master WHERE cardID=@cardId";
                SqlCommand deleteCmd = new SqlCommand(deleteQuery, con);
                deleteCmd.Parameters.AddWithValue("@cardId", cardId);
                deleteCmd.ExecuteNonQuery();

                return Ok(new
                {
                    Status = true,
                    Message = "Loyalty card deleted successfully",
                    DeletedCardID = cardId,
                    ResponseTime = DateTime.Now
                });
            }
        }



    }
}
